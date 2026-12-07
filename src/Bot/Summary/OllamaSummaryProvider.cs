using System.ComponentModel;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bot.Logging;
using Bot.Subtitles;
using Microsoft.Extensions.Options;

namespace Bot.Summary;

public sealed class OllamaSummaryProvider : IAiSummaryProvider
{
    public const string HttpClientName = "ollama";
    private const string Component = "worker.summary_provider.ollama";
    // Leave room for the model's chat template and special tokens. For Qwen's
    // byte-level tokenizer, the UTF-8 size bounds the token count of our text.
    private const int TemplateTokenReserve = 512;
    private static readonly int PromptOverheadBytes = Math.Max(
        Encoding.UTF8.GetByteCount(SummaryPromptBuilder.BuildChunkSummary("x", int.MaxValue, int.MaxValue)) - 1,
        Encoding.UTF8.GetByteCount(SummaryPromptBuilder.BuildMergePrompt(["x"]))
            - Encoding.UTF8.GetByteCount(SummaryPromptBuilder.BuildMergeInput(["x"])));

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptions<OllamaOptions> _options;
    private readonly ITraceLogger _traceLogger;
    private readonly IExternalProcessRunner? _processRunner;

    public OllamaSummaryProvider(
        IHttpClientFactory httpClientFactory,
        IOptions<OllamaOptions> options,
        ITraceLogger traceLogger,
        IExternalProcessRunner? processRunner = null)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
        _traceLogger = traceLogger;
        _processRunner = processRunner;
    }

    public async Task<SummaryResult> GenerateSummaryAsync(
        string subtitleText,
        string? language,
        string traceId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(subtitleText))
        {
            throw new ArgumentException("Subtitle text is required.", nameof(subtitleText));
        }

        if (string.IsNullOrWhiteSpace(traceId))
        {
            throw new ArgumentException("Trace ID is required.", nameof(traceId));
        }

        var options = _options.Value;
        var timeout = TimeSpan.FromSeconds(options.TimeoutSeconds <= 0 ? 120 : options.TimeoutSeconds);
        var retryCount = Math.Max(0, options.RetryCount);
        var retryBaseDelayMs = Math.Max(50, options.RetryBaseDelayMs);
        var configuredInputBytes = options.MaxInputBytes <= 0 ? 262_144 : options.MaxInputBytes;
        var maxPromptBytes = (long)options.ContextTokens - options.MaxOutputTokens - TemplateTokenReserve;
        if (options.MaxOutputTokens <= 0 || maxPromptBytes < PromptOverheadBytes + 4)
        {
            throw new AiSummaryProviderException(
                AiSummaryErrorCode.ProviderFailed,
                "Ollama context budget must leave room for the prompt and generation.");
        }

        var maxInputBytes = (int)Math.Min(configuredInputBytes, maxPromptBytes - PromptOverheadBytes);

        if (!Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var baseUri))
        {
            throw new AiSummaryProviderException(
                AiSummaryErrorCode.ProviderFailed,
                "Ollama base URL is invalid.");
        }

        var endpointUri = new Uri(baseUri, "/api/generate");
        var inputBytes = Encoding.UTF8.GetByteCount(subtitleText);
        var tokenizerPath = GetTokenizerPath(options);
        var tokenCountingAvailable = tokenizerPath is not null;
        var budget = new PromptBudget(
            (int)maxPromptBytes, maxInputBytes, configuredInputBytes,
            tokenCountingAvailable ? CountTokensAsync : null);
        var transcriptChunks = await PlanTextPartsAsync(
            subtitleText, SummaryPromptBuilder.Build, budget, maxInputBytes, cancellationToken,
            SummaryPromptBuilder.BuildFragmentSummary);
        var wasChunked = transcriptChunks.Count > 1;

        await _traceLogger.InfoAsync(
            component: Component,
            message: "ollama_summary_started",
            traceId: traceId,
            details: new
            {
                endpoint = endpointUri.GetLeftPart(UriPartial.Authority),
                options.Model,
                options.ThinkingLevel,
                options.Temperature,
                options.ContextTokens,
                options.MaxOutputTokens,
                inputBytes,
                maxInputBytes,
                fullPromptTokens = wasChunked ? null : transcriptChunks[0].PromptTokens,
                chunkCount = transcriptChunks.Count,
                wasChunked
            },
            cancellationToken: cancellationToken);

        try
        {
            var summaryText = await SummarizeTranscriptAsync(
                transcriptChunks,
                endpointUri,
                options,
                timeout,
                retryCount,
                retryBaseDelayMs,
                budget,
                traceId,
                cancellationToken);

            await _traceLogger.InfoAsync(
                component: Component,
                message: "ollama_summary_completed",
                traceId: traceId,
                details: new
                {
                    options.Model,
                    summaryLength = summaryText.Length,
                    inputBytes,
                    chunkCount = transcriptChunks.Count,
                    wasChunked
                },
                cancellationToken: cancellationToken);

            return new SummaryResult(
                SummaryText: summaryText,
                Model: options.Model,
                Provider: "ollama",
                PromptVersion: SummaryPromptBuilder.PromptVersion);
        }
        catch (AiSummaryProviderException ex)
        {
            await _traceLogger.ErrorAsync(
                component: Component,
                message: "ollama_summary_failed",
                exception: ex,
                traceId: traceId,
                details: new
                {
                    ex.Code,
                    inputBytes,
                    chunkCount = transcriptChunks.Count,
                    wasChunked
                },
                cancellationToken: cancellationToken);
            throw;
        }

        async Task<int?> CountTokensAsync(string prompt, CancellationToken token)
        {
            if (!tokenCountingAvailable || tokenizerPath is null)
            {
                return null;
            }

            var count = await TryCountPromptTokensAsync(endpointUri, prompt, options, tokenizerPath, timeout, token);
            tokenCountingAvailable = count is not null;
            return count;
        }
    }

    private async Task<string> SummarizeTranscriptAsync(
        IReadOnlyList<TextPart> transcriptChunks,
        Uri endpointUri,
        OllamaOptions options,
        TimeSpan timeout,
        int retryCount,
        int retryBaseDelayMs,
        PromptBudget budget,
        string traceId,
        CancellationToken cancellationToken)
    {
        if (transcriptChunks.Count == 0)
        {
            throw new AiSummaryProviderException(
                AiSummaryErrorCode.ProviderFailed,
                "Subtitle splitting produced no chunks.");
        }

        var partialSummaries = new List<string>(transcriptChunks.Count);
        for (var index = 0; index < transcriptChunks.Count; index++)
        {
            var transcriptChunk = transcriptChunks[index];
            var prompt = transcriptChunk.CheckedPrompt
                ?? SummaryPromptBuilder.BuildChunkSummary(transcriptChunk.Text, index + 1, transcriptChunks.Count);
            var chunkSummary = await GenerateWithRetriesAsync(
                endpointUri,
                prompt,
                options,
                timeout,
                retryCount,
                retryBaseDelayMs,
                traceId,
                stage: "transcript_chunk",
                stageIndex: index + 1,
                stageCount: transcriptChunks.Count,
                inputBytes: Encoding.UTF8.GetByteCount(transcriptChunk.Text),
                mergeRound: null,
                cancellationToken,
                transcriptChunk.PromptTokens);
            partialSummaries.Add(chunkSummary);
        }

        return await MergeSummariesAsync(
            partialSummaries,
            endpointUri,
            options,
            timeout,
            retryCount,
            retryBaseDelayMs,
            budget,
            traceId,
            cancellationToken);
    }

    private async Task<string> MergeSummariesAsync(
        IReadOnlyList<string> partialSummaries,
        Uri endpointUri,
        OllamaOptions options,
        TimeSpan timeout,
        int retryCount,
        int retryBaseDelayMs,
        PromptBudget budget,
        string traceId,
        CancellationToken cancellationToken)
    {
        if (partialSummaries.Count == 0)
        {
            throw new AiSummaryProviderException(
                AiSummaryErrorCode.ProviderFailed,
                "Partial summary list is empty.");
        }

        var current = partialSummaries.ToList();
        var stalledMergeRounds = 0;
        var mergeRound = 0;

        while (current.Count > 1)
        {
            mergeRound++;
            var batches = await PlanMergeBatchesAsync(current, budget, cancellationToken);
            if (batches.Count == current.Count
                || batches.Any(batch => !batch.Fits))
            {
                stalledMergeRounds++;
                if (stalledMergeRounds > 2)
                {
                    break;
                }

                var condensed = await CondenseSummariesAsync(
                    current,
                    endpointUri,
                    options,
                    timeout,
                    retryCount,
                    retryBaseDelayMs,
                    budget,
                    traceId,
                    mergeRound,
                    cancellationToken);
                if (condensed.SequenceEqual(current))
                {
                    break;
                }

                current = condensed;
                continue;
            }

            stalledMergeRounds = 0;
            var merged = new List<string>(batches.Count);
            for (var index = 0; index < batches.Count; index++)
            {
                var batch = batches[index];
                if (batch.Summaries.Count == 1)
                {
                    merged.Add(batch.Summaries[0]);
                    continue;
                }

                var mergeInput = SummaryPromptBuilder.BuildMergeInput(batch.Summaries);
                var mergedSummary = await GenerateWithRetriesAsync(
                    endpointUri,
                    SummaryPromptBuilder.BuildMergePrompt(batch.Summaries, isFinalMerge: batches.Count == 1),
                    options,
                    timeout,
                    retryCount,
                    retryBaseDelayMs,
                    traceId,
                    stage: "merge_batch",
                    stageIndex: index + 1,
                    stageCount: batches.Count,
                    inputBytes: Encoding.UTF8.GetByteCount(mergeInput),
                    mergeRound,
                    cancellationToken,
                    batch.PromptTokens);
                merged.Add(mergedSummary);
            }

            current = merged;
        }

        if (current.Count == 1)
        {
            return current[0];
        }

        throw new AiSummaryProviderException(
            AiSummaryErrorCode.ProviderFailed,
            "Failed to compact partial summaries for final merge.");
    }

    private async Task<List<string>> CondenseSummariesAsync(
        IReadOnlyList<string> summaries,
        Uri endpointUri,
        OllamaOptions options,
        TimeSpan timeout,
        int retryCount,
        int retryBaseDelayMs,
        PromptBudget budget,
        string traceId,
        int mergeRound,
        CancellationToken cancellationToken)
    {
        var condensed = new List<string>(summaries.Count);

        for (var index = 0; index < summaries.Count; index++)
        {
            var parts = await PlanTextPartsAsync(
                summaries[index], SummaryPromptBuilder.BuildCondensePrompt, budget, budget.FallbackInputBytes, cancellationToken);
            var condensedParts = new List<string>(parts.Count);
            foreach (var part in parts)
            {
                condensedParts.Add(await GenerateWithRetriesAsync(
                    endpointUri,
                    part.CheckedPrompt ?? SummaryPromptBuilder.BuildCondensePrompt(part.Text),
                    options,
                    timeout,
                    retryCount,
                    retryBaseDelayMs,
                    traceId,
                    stage: "condense_summary",
                    stageIndex: index + 1,
                    stageCount: summaries.Count,
                    inputBytes: Encoding.UTF8.GetByteCount(part.Text),
                    mergeRound,
                    cancellationToken,
                    part.PromptTokens));
            }

            var condensedSummary = string.Join("\n\n", condensedParts);
            var original = summaries[index];
            condensed.Add(Encoding.UTF8.GetByteCount(condensedSummary) < Encoding.UTF8.GetByteCount(original)
                ? condensedSummary
                : original);
        }

        return condensed;
    }

    private async Task<string> GenerateWithRetriesAsync(
        Uri endpointUri,
        string prompt,
        OllamaOptions options,
        TimeSpan timeout,
        int retryCount,
        int retryBaseDelayMs,
        string traceId,
        string stage,
        int stageIndex,
        int stageCount,
        int inputBytes,
        int? mergeRound,
        CancellationToken cancellationToken,
        int? verifiedPromptTokens = null)
    {
        await _traceLogger.InfoAsync(
            component: Component,
            message: "ollama_summary_stage_started",
            traceId: traceId,
            details: new
            {
                stage,
                stageIndex,
                stageCount,
                inputBytes,
                verifiedPromptTokens,
                mergeRound
            },
            cancellationToken: cancellationToken);

        for (var attempt = 0; attempt <= retryCount; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                using var response = await SendGenerateRequestAsync(
                    endpointUri,
                    prompt,
                    options,
                    timeout,
                    cancellationToken,
                    verifiedPromptTokens);

                var payload = response.RootElement;
                var promptTokens = ReadMetric(payload, "prompt_eval_count");
                var cachedPromptTokens = ReadMetric(payload, "prompt_eval_cached_count");
                var generatedTokens = ReadMetric(payload, "eval_count");
                var generationNanoseconds = ReadMetric(payload, "eval_duration");
                var doneReason = payload.TryGetProperty("done_reason", out var reason)
                    && reason.ValueKind == JsonValueKind.String ? reason.GetString() : null;
                var responseError = ReadSummaryText(payload, doneReason, out var summaryText);

                var details = new
                {
                    stage,
                    stageIndex,
                    stageCount,
                    attempt,
                    inputBytes,
                    summaryLength = responseError is null ? (int?)summaryText.Length : null,
                    mergeRound,
                    options.ContextTokens,
                    options.MaxOutputTokens,
                    doneReason,
                    promptTokens,
                    cachedPromptTokens,
                    generatedTokens,
                    totalTokens = promptTokens + generatedTokens,
                    generationMs = generationNanoseconds / 1_000_000d,
                    generationTokensPerSecond = generationNanoseconds > 0
                        ? generatedTokens * 1_000_000_000d / generationNanoseconds
                        : null
                };

                if (responseError is not null)
                {
                    var invalidResponse = new AiSummaryProviderException(AiSummaryErrorCode.InvalidResponse, responseError);
                    await _traceLogger.ErrorAsync(
                        component: Component,
                        message: "ollama_summary_stage_invalid_response",
                        exception: invalidResponse,
                        traceId: traceId,
                        details: details,
                        cancellationToken: cancellationToken);
                    throw invalidResponse;
                }

                await _traceLogger.InfoAsync(
                    component: Component,
                    message: "ollama_summary_stage_completed",
                    traceId: traceId,
                    details: details,
                    cancellationToken: cancellationToken);

                return summaryText;
            }
            catch (AiSummaryProviderException ex) when (OllamaErrorMapper.IsTransient(ex.Code) && attempt < retryCount)
            {
                await _traceLogger.ErrorAsync(
                    component: Component,
                    message: "ollama_summary_retry_scheduled",
                    exception: ex,
                    traceId: traceId,
                    details: new
                    {
                        attempt,
                        ex.Code,
                        stage,
                        stageIndex,
                        stageCount,
                        mergeRound
                    },
                    cancellationToken: cancellationToken);

                var delayMs = retryBaseDelayMs * (int)Math.Pow(2, attempt);
                await Task.Delay(TimeSpan.FromMilliseconds(delayMs), cancellationToken);
            }
        }

        throw new AiSummaryProviderException(
            AiSummaryErrorCode.ProviderFailed,
            "Ollama summary generation failed after retries.");
    }

    private static async Task<List<TextPart>> PlanTextPartsAsync(
        string text,
        Func<string, string> buildPrompt,
        PromptBudget budget,
        int fallbackBytes,
        CancellationToken cancellationToken,
        Func<string, string>? buildFragmentPrompt = null)
    {
        var pending = new Stack<string>();
        pending.Push(text.Trim());
        var parts = new List<TextPart>();
        var countTokens = budget.CountTokens;
        while (pending.TryPop(out var candidate))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bytes = Encoding.UTF8.GetByteCount(candidate);
            if (bytes <= fallbackBytes)
            {
                parts.Add(new TextPart(candidate));
                continue;
            }

            if (countTokens is null)
            {
                parts.AddRange(SummaryInputLimiter.SplitUtf8(candidate, fallbackBytes).Select(part => new TextPart(part)));
                continue;
            }

            if (bytes <= budget.MaxPartBytes)
            {
                var prompt = (parts.Count > 0 || pending.Count > 0)
                    ? (buildFragmentPrompt ?? buildPrompt)(candidate)
                    : buildPrompt(candidate);
                var tokenCount = await countTokens(prompt, cancellationToken);
                if (tokenCount is null)
                {
                    countTokens = null;
                    pending.Push(candidate);
                    continue;
                }

                if (BufferedPromptTokens(tokenCount.Value) <= budget.MaxPromptBytes)
                {
                    parts.Add(new TextPart(candidate, prompt, tokenCount));
                    continue;
                }
            }

            var boundary = SummaryInputLimiter.FindMidpointBoundary(candidate);
            pending.Push(candidate[boundary..].Trim());
            pending.Push(candidate[..boundary].Trim());
        }

        return parts;
    }

    private static async Task<List<MergeBatch>> PlanMergeBatchesAsync(
        IReadOnlyList<string> summaries,
        PromptBudget budget,
        CancellationToken cancellationToken)
    {
        if (budget.CountTokens is null)
        {
            return BuildByteLimitedMergeBatches(summaries, budget.FallbackInputBytes)
                .Select(batch => new MergeBatch(batch, batch.Count > 1
                    || EstimateMergeItemBytes(batch[0]) <= budget.FallbackInputBytes))
                .ToList();
        }

        var all = await CheckBatchAsync(summaries);
        if (all.Fits)
        {
            return [all];
        }

        var batches = new List<MergeBatch>();
        MergeBatch? previous = null;
        foreach (var summary in summaries)
        {
            var candidate = previous is null
                ? await CheckBatchAsync([summary])
                : await CheckBatchAsync([.. previous.Summaries, summary]);
            if (previous is not null && !candidate.Fits)
            {
                batches.Add(previous);
                candidate = await CheckBatchAsync([summary]);
            }

            previous = candidate;
        }

        if (previous is not null)
        {
            batches.Add(previous);
        }

        return batches;

        async Task<MergeBatch> CheckBatchAsync(IReadOnlyList<string> batch)
        {
            var inputBytes = batch.Sum(item => (long)EstimateMergeItemBytes(item));
            if (inputBytes <= budget.FallbackInputBytes)
            {
                return new MergeBatch(batch, true);
            }

            if (inputBytes > budget.MaxPartBytes)
            {
                return new MergeBatch(batch, false);
            }

            var prompt = SummaryPromptBuilder.BuildMergePrompt(batch, isFinalMerge: batch.Count == summaries.Count);
            var tokenCount = await budget.CountTokens(prompt, cancellationToken);
            return new MergeBatch(batch, tokenCount is int count && BufferedPromptTokens(count) <= budget.MaxPromptBytes, tokenCount);
        }
    }

    private static List<List<string>> BuildByteLimitedMergeBatches(IReadOnlyList<string> partialSummaries, int maxInputBytes)
    {
        var batches = new List<List<string>>();
        var currentBatch = new List<string>();
        var currentBytes = 0;

        foreach (var summary in partialSummaries)
        {
            var normalized = summary.Trim();
            if (normalized.Length == 0)
            {
                continue;
            }

            var estimatedBytes = EstimateMergeItemBytes(normalized);
            if (currentBatch.Count > 0 && currentBytes + estimatedBytes > maxInputBytes)
            {
                batches.Add(currentBatch);
                currentBatch = new List<string>();
                currentBytes = 0;
            }

            currentBatch.Add(normalized);
            currentBytes += estimatedBytes;
        }

        if (currentBatch.Count > 0)
        {
            batches.Add(currentBatch);
        }

        return batches;
    }

    private static int EstimateMergeItemBytes(string text)
    {
        return Encoding.UTF8.GetByteCount(text) + 32;
    }

    private async Task<JsonDocument> SendGenerateRequestAsync(
        Uri endpointUri,
        string prompt,
        OllamaOptions options,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        int? verifiedPromptTokens)
    {
        var promptBudget = verifiedPromptTokens is int count
            ? BufferedPromptTokens(count)
            : Encoding.UTF8.GetByteCount(prompt);
        if (promptBudget + (long)options.MaxOutputTokens + TemplateTokenReserve > options.ContextTokens)
        {
            throw new AiSummaryProviderException(AiSummaryErrorCode.ProviderFailed, "Ollama prompt exceeds the context budget.");
        }

        var client = _httpClientFactory.CreateClient(HttpClientName);
        using var request = new HttpRequestMessage(HttpMethod.Post, endpointUri)
        {
            Content = JsonContent.Create(
                CreateGenerateRequest(prompt, options),
                options: JsonOptions)
        };

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AiSummaryProviderException(AiSummaryErrorCode.Timeout, "Ollama request timed out.");
        }
        catch (HttpRequestException ex)
        {
            throw new AiSummaryProviderException(
                AiSummaryErrorCode.ModelUnavailable,
                "Ollama host is unavailable.",
                ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var code = OllamaErrorMapper.FromHttpStatus(response.StatusCode);
                throw new AiSummaryProviderException(
                    code,
                    $"Ollama returned HTTP {(int)response.StatusCode} ({response.StatusCode}).");
            }

            string content;
            try
            {
                content = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new AiSummaryProviderException(AiSummaryErrorCode.Timeout, "Ollama response read timed out.");
            }

            return ParseGenerateResponse(content);
        }
    }

    private async Task<int?> TryCountPromptTokensAsync(
        Uri endpointUri,
        string prompt,
        OllamaOptions options,
        string tokenizerPath,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        using var probeCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var probeTimeout = TimeSpan.FromSeconds(Math.Min(timeout.TotalSeconds, 15));
        probeCts.CancelAfter(probeTimeout);
        try
        {
            var client = _httpClientFactory.CreateClient(HttpClientName);
            var probe = CreateGenerateRequest(prompt, options, renderOnly: true);
            using var response = await client.PostAsJsonAsync(endpointUri, probe, JsonOptions, probeCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(probeCts.Token);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: probeCts.Token);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("_debug_info", out var debug)
                || debug.ValueKind != JsonValueKind.Object
                || !debug.TryGetProperty("rendered_template", out var rendered)
                || rendered.ValueKind != JsonValueKind.String
                || string.IsNullOrEmpty(rendered.GetString()))
            {
                return null;
            }

            var scriptPath = Path.Combine(AppContext.BaseDirectory, "Tools", "count_tokens.py");
            var python = OperatingSystem.IsWindows() ? "python" : "python3";
            var result = await _processRunner!.RunAsync(
                python,
                ["-X", "utf8", scriptPath, tokenizerPath],
                probeTimeout,
                probeCts.Token,
                rendered.GetString());
            return !result.TimedOut && result.ExitCode == 0 && int.TryParse(result.StandardOutput, out var count) && count > 0
                ? count
                : null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or Win32Exception)
        {
            return null;
        }
    }

    private string? GetTokenizerPath(OllamaOptions options)
    {
        if (_processRunner is null)
        {
            return null;
        }

        var model = options.Model.Split(':', 2)[0];
        string tokenizerFile;
        if (model.Equals("qwen4", StringComparison.OrdinalIgnoreCase)
            || model.Equals("qwen4-35b-a3b", StringComparison.OrdinalIgnoreCase)
            || model.StartsWith("qwen4-35b-a3b-", StringComparison.OrdinalIgnoreCase))
        {
            tokenizerFile = "qwen4-tokenizer.json";
        }
        else if (model.Equals("qwen3.8", StringComparison.OrdinalIgnoreCase)
            || model.StartsWith("qwen3.8-27b-", StringComparison.OrdinalIgnoreCase))
        {
            tokenizerFile = "qwen3.8-tokenizer.json";
        }
        else
        {
            return null;
        }

        return options.QwenTokenizerPath ?? Path.Combine(AppContext.BaseDirectory, "Tools", tokenizerFile);
    }

    // The local Qwen tokenizer has undercounted real prompts versus Ollama.
    private static long BufferedPromptTokens(int tokenCount) => tokenCount + (tokenCount + 9L) / 10 + 512;

    private static OllamaGenerateRequest CreateGenerateRequest(string prompt, OllamaOptions options, bool renderOnly = false)
    {
        return new OllamaGenerateRequest(
            Model: options.Model,
            Prompt: prompt,
            Stream: false,
            Truncate: false,
            Shift: false,
            Think: string.IsNullOrWhiteSpace(options.ThinkingLevel) ? null : options.ThinkingLevel.Trim(),
            Options: new OllamaGenerateOptions(options.Temperature, options.ContextTokens, renderOnly ? 1 : options.MaxOutputTokens),
            RenderOnly: renderOnly);
    }

    private static JsonDocument ParseGenerateResponse(string responseJson)
    {
        if (string.IsNullOrWhiteSpace(responseJson))
        {
            throw new AiSummaryProviderException(
                AiSummaryErrorCode.InvalidResponse,
                "Ollama returned an empty response.");
        }

        try
        {
            var document = JsonDocument.Parse(responseJson);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                return document;
            }

            document.Dispose();
            throw new AiSummaryProviderException(AiSummaryErrorCode.InvalidResponse, "Ollama response JSON must be an object.");
        }
        catch (JsonException ex)
        {
            throw new AiSummaryProviderException(
                AiSummaryErrorCode.InvalidResponse,
                "Failed to parse Ollama response JSON.",
                ex);
        }
    }

    private static long? ReadMetric(JsonElement response, string name)
    {
        return response.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt64(out var count)
            && count >= 0 ? count : null;
    }

    private static string? ReadSummaryText(JsonElement response, string? doneReason, out string summaryText)
    {
        summaryText = string.Empty;
        if (doneReason == "length"
            || (response.TryGetProperty("done", out var done) && done.ValueKind == JsonValueKind.False))
        {
            return "Ollama generation stopped before completing.";
        }

        if (!response.TryGetProperty("response", out var responseElement)
            || responseElement.ValueKind != JsonValueKind.String)
        {
            return "Ollama response does not contain a valid 'response' field.";
        }

        summaryText = SummaryThinking.Strip(responseElement.GetString()!.Trim());
        return summaryText.Length == 0 || summaryText.StartsWith("<think>", StringComparison.Ordinal)
            ? "Ollama response has no completed summary."
            : null;
    }

    private sealed record OllamaGenerateRequest(
        string Model,
        string Prompt,
        bool Stream,
        bool Truncate,
        bool Shift,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Think,
        OllamaGenerateOptions Options,
        [property: JsonPropertyName("_debug_render_only"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        bool RenderOnly);

    private sealed record OllamaGenerateOptions(
        double Temperature,
        [property: JsonPropertyName("num_ctx")] int ContextTokens,
        [property: JsonPropertyName("num_predict")] int MaxOutputTokens);

    private sealed record PromptBudget(
        int MaxPromptBytes, int FallbackInputBytes, int MaxPartBytes,
        Func<string, CancellationToken, Task<int?>>? CountTokens);

    private sealed record TextPart(string Text, string? CheckedPrompt = null, int? PromptTokens = null);

    private sealed record MergeBatch(IReadOnlyList<string> Summaries, bool Fits, int? PromptTokens = null);
}
