using System.Net.Http.Json;
using System.Text.Json;
using Bot.Logging;
using Microsoft.Extensions.Options;

namespace Bot.Summary;

public sealed class OllamaSummaryProvider : IAiSummaryProvider
{
    public const string HttpClientName = "ollama";
    private const string Component = "worker.summary_provider.ollama";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptions<OllamaOptions> _options;
    private readonly ITraceLogger _traceLogger;

    public OllamaSummaryProvider(
        IHttpClientFactory httpClientFactory,
        IOptions<OllamaOptions> options,
        ITraceLogger traceLogger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
        _traceLogger = traceLogger;
    }

    public async Task<SummaryResult> GenerateSummaryAsync(
        string subtitleText,
        string? language,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(subtitleText))
        {
            throw new ArgumentException("Subtitle text is required.", nameof(subtitleText));
        }

        var traceId = Guid.NewGuid().ToString("N");
        var options = _options.Value;
        var timeout = TimeSpan.FromSeconds(options.TimeoutSeconds <= 0 ? 120 : options.TimeoutSeconds);
        var retryCount = Math.Max(0, options.RetryCount);
        var retryBaseDelayMs = Math.Max(50, options.RetryBaseDelayMs);
        var maxInputBytes = options.MaxInputBytes <= 0 ? 262_144 : options.MaxInputBytes;

        if (!Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var baseUri))
        {
            throw new AiSummaryProviderException(
                AiSummaryErrorCode.ProviderFailed,
                "Ollama base URL is invalid.");
        }

        var endpointUri = new Uri(baseUri, "/api/generate");
        var limitedText = SummaryInputLimiter.LimitUtf8(subtitleText, maxInputBytes, out var wasTruncated);
        var prompt = SummaryPromptBuilder.Build(limitedText, language);
        var inputBytes = System.Text.Encoding.UTF8.GetByteCount(limitedText);

        await _traceLogger.InfoAsync(
            component: Component,
            message: "ollama_summary_started",
            traceId: traceId,
            details: new
            {
                endpoint = endpointUri.GetLeftPart(UriPartial.Authority),
                options.Model,
                options.Temperature,
                inputBytes,
                maxInputBytes,
                wasTruncated
            },
            cancellationToken: cancellationToken);

        for (var attempt = 0; attempt <= retryCount; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var summaryText = await SendGenerateRequestAsync(
                    endpointUri,
                    prompt,
                    options,
                    timeout,
                    cancellationToken);

                await _traceLogger.InfoAsync(
                    component: Component,
                    message: "ollama_summary_completed",
                    traceId: traceId,
                    details: new
                    {
                        attempt,
                        options.Model,
                        summaryLength = summaryText.Length,
                        inputBytes,
                        wasTruncated
                    },
                    cancellationToken: cancellationToken);

                return new SummaryResult(
                    SummaryText: summaryText,
                    Model: options.Model,
                    Provider: "ollama",
                    PromptVersion: SummaryPromptBuilder.PromptVersion);
            }
            catch (AiSummaryProviderException ex) when (OllamaErrorMapper.IsTransient(ex.Code) && attempt < retryCount)
            {
                await _traceLogger.ErrorAsync(
                    component: Component,
                    message: "ollama_summary_retry_scheduled",
                    exception: ex,
                    traceId: traceId,
                    details: new { attempt, ex.Code },
                    cancellationToken: cancellationToken);

                var delayMs = retryBaseDelayMs * (int)Math.Pow(2, attempt);
                await Task.Delay(TimeSpan.FromMilliseconds(delayMs), cancellationToken);
            }
            catch (AiSummaryProviderException ex)
            {
                await _traceLogger.ErrorAsync(
                    component: Component,
                    message: "ollama_summary_failed",
                    exception: ex,
                    traceId: traceId,
                    details: new { attempt, ex.Code, inputBytes, wasTruncated },
                    cancellationToken: cancellationToken);
                throw;
            }
        }

        throw new AiSummaryProviderException(
            AiSummaryErrorCode.ProviderFailed,
            "Ollama summary generation failed after retries.");
    }

    private async Task<string> SendGenerateRequestAsync(
        Uri endpointUri,
        string prompt,
        OllamaOptions options,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient(HttpClientName);
        using var request = new HttpRequestMessage(HttpMethod.Post, endpointUri)
        {
            Content = JsonContent.Create(
                new OllamaGenerateRequest(
                    Model: options.Model,
                    Prompt: prompt,
                    Stream: false,
                    Options: new OllamaGenerateOptions(options.Temperature)),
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

            return ParseSummaryText(content);
        }
    }

    private static string ParseSummaryText(string responseJson)
    {
        if (string.IsNullOrWhiteSpace(responseJson))
        {
            throw new AiSummaryProviderException(
                AiSummaryErrorCode.InvalidResponse,
                "Ollama returned an empty response.");
        }

        try
        {
            using var document = JsonDocument.Parse(responseJson);
            if (!document.RootElement.TryGetProperty("response", out var responseElement)
                || responseElement.ValueKind != JsonValueKind.String)
            {
                throw new AiSummaryProviderException(
                    AiSummaryErrorCode.InvalidResponse,
                    "Ollama response does not contain a valid 'response' field.");
            }

            var text = responseElement.GetString()?.Trim();
            if (string.IsNullOrWhiteSpace(text))
            {
                throw new AiSummaryProviderException(
                    AiSummaryErrorCode.InvalidResponse,
                    "Ollama response field 'response' is empty.");
            }

            return text;
        }
        catch (JsonException ex)
        {
            throw new AiSummaryProviderException(
                AiSummaryErrorCode.InvalidResponse,
                "Failed to parse Ollama response JSON.",
                ex);
        }
    }

    private sealed record OllamaGenerateRequest(
        string Model,
        string Prompt,
        bool Stream,
        OllamaGenerateOptions Options);

    private sealed record OllamaGenerateOptions(double Temperature);
}
