using Bot.Logging;
using Microsoft.Extensions.Options;

namespace Bot.Subtitles;

public sealed class YtDlpSubtitleProvider : ISubtitleProvider
{
    private const string Component = "worker.subtitle_provider.yt_dlp";
    private readonly IExternalProcessRunner _processRunner;
    private readonly IOptions<YtDlpOptions> _options;
    private readonly ITraceLogger _traceLogger;

    public YtDlpSubtitleProvider(
        IExternalProcessRunner processRunner,
        IOptions<YtDlpOptions> options,
        ITraceLogger traceLogger)
    {
        _processRunner = processRunner;
        _options = options;
        _traceLogger = traceLogger;
    }

    public async Task<SubtitleResult> GetAutoSubtitlesAsync(
        string videoUrl,
        string traceId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(videoUrl))
        {
            throw new ArgumentException("Video URL is required.", nameof(videoUrl));
        }

        if (string.IsNullOrWhiteSpace(traceId))
        {
            throw new ArgumentException("Trace ID is required.", nameof(traceId));
        }

        var options = _options.Value;
        var timeout = TimeSpan.FromSeconds(options.TimeoutSeconds <= 0 ? 120 : options.TimeoutSeconds);
        var tempDir = Path.Combine(Path.GetTempPath(), $"yt-dlp-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        ProcessExecutionResult? processResult = null;
        string? selectedSubtitleSelector = null;
        string? selectedBaseLanguage = null;
        string? selectedSubtitleSource = null;
        IReadOnlyList<string>? currentArguments = null;
        var step = "list-subs";

        try
        {
            var outputTemplate = Path.Combine(tempDir, "%(id)s.%(ext)s");
            var listArgs = YtDlpArgumentBuilder.BuildListSubtitles(videoUrl);
            currentArguments = listArgs;

            await _traceLogger.InfoAsync(
                component: Component,
                message: "yt_dlp_list_subs_started",
                traceId: traceId,
                details: new
                {
                    videoUrl,
                    options.BinaryPath,
                    timeoutSeconds = timeout.TotalSeconds
                },
                cancellationToken: cancellationToken);

            processResult = await RunYtDlpAsync(
                binaryPath: options.BinaryPath,
                arguments: listArgs,
                timeout: timeout,
                step: step,
                cancellationToken: cancellationToken);

            await _traceLogger.InfoAsync(
                component: Component,
                message: "yt_dlp_list_subs_completed",
                traceId: traceId,
                details: new
                {
                    videoUrl,
                    timeoutSeconds = timeout.TotalSeconds,
                    exitCode = processResult.ExitCode,
                    stdOut = TrimForLog(processResult.StandardOutput),
                    stdErr = TrimForLog(processResult.StandardError)
                },
                cancellationToken: cancellationToken);

            var listOutput = CombineToolOutput(processResult);
            EnsureYtDlpSucceeded(processResult, listOutput, step);

            var selection = YtDlpSubtitleListParser.SelectBestSubtitle(listOutput);
            if (selection is null)
            {
                throw new SubtitleProviderException(
                    SubtitleErrorCode.NoSubtitles,
                    "Subtitle track was not found.");
            }

            selectedSubtitleSelector = selection.Selector;
            selectedBaseLanguage = selection.BaseLanguage;
            selectedSubtitleSource = selection.Source;

            await _traceLogger.InfoAsync(
                component: Component,
                message: "yt_dlp_subtitle_selected",
                traceId: traceId,
                details: new
                {
                    videoUrl,
                    timeoutSeconds = timeout.TotalSeconds,
                    selectedSubtitleSelector,
                    selectedBaseLanguage,
                    selectedSubtitleSource
                },
                cancellationToken: cancellationToken);

            step = "download";
            var downloadArgs = YtDlpArgumentBuilder.BuildDownload(
                videoUrl,
                outputTemplate,
                selectedSubtitleSelector,
                selectedSubtitleSource);
            currentArguments = downloadArgs;

            await _traceLogger.InfoAsync(
                component: Component,
                message: "yt_dlp_started",
                traceId: traceId,
                details: new
                {
                    videoUrl,
                    options.BinaryPath,
                    timeoutSeconds = timeout.TotalSeconds,
                    selectedSubtitleSelector,
                    selectedBaseLanguage,
                    selectedSubtitleSource
                },
                cancellationToken: cancellationToken);

            processResult = await RunYtDlpAsync(
                binaryPath: options.BinaryPath,
                arguments: downloadArgs,
                timeout: timeout,
                step: step,
                cancellationToken: cancellationToken);

            EnsureYtDlpSucceeded(processResult, CombineToolOutput(processResult), step);

            var subtitleFile = FindSubtitleFile(tempDir);
            if (subtitleFile is null)
            {
                var classified = YtDlpErrorClassifier.Classify(CombineToolOutput(processResult));
                throw new SubtitleProviderException(
                    classified == SubtitleErrorCode.ExternalToolFailed ? SubtitleErrorCode.NoSubtitles : classified,
                    "yt-dlp completed successfully but subtitle file was not produced.");
            }

            var rawXml = await File.ReadAllTextAsync(subtitleFile, cancellationToken);
            var parsed = YtDlpXmlSubtitleParser.Parse(rawXml);

            await _traceLogger.InfoAsync(
                component: Component,
                message: "yt_dlp_completed",
                traceId: traceId,
                details: new
                {
                    videoUrl,
                    timeoutSeconds = timeout.TotalSeconds,
                    selectedSubtitleSelector,
                    selectedBaseLanguage,
                    processResult.ExitCode,
                    subtitleFile = Path.GetFileName(subtitleFile),
                    parsed.Language,
                    subtitleLength = parsed.Text.Length,
                    selectedSubtitleSource,
                    stdOut = TrimForLog(processResult.StandardOutput),
                    stdErr = TrimForLog(processResult.StandardError)
                },
                cancellationToken: cancellationToken);

            return new SubtitleResult(
                Text: parsed.Text,
                Language: parsed.Language,
                Source: selectedSubtitleSource,
                RawXml: rawXml);
        }
        catch (SubtitleProviderException ex)
        {
            await _traceLogger.ErrorAsync(
                component: Component,
                message: "yt_dlp_failed",
                exception: ex,
                traceId: traceId,
                details: new
                {
                    ex.Code,
                    step,
                    videoUrl,
                    timeoutSeconds = timeout.TotalSeconds,
                    binaryPath = options.BinaryPath,
                    arguments = currentArguments,
                    selectedSubtitleSelector,
                    selectedBaseLanguage,
                    selectedSubtitleSource,
                    exitCode = processResult?.ExitCode,
                    timedOut = processResult?.TimedOut,
                    stdOut = TrimForLog(processResult?.StandardOutput),
                    stdErr = TrimForLog(processResult?.StandardError)
                },
                cancellationToken: cancellationToken);
            throw;
        }
        finally
        {
            TryDeleteDirectory(tempDir);
        }
    }

    private async Task<ProcessExecutionResult> RunYtDlpAsync(
        string binaryPath,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        string step,
        CancellationToken cancellationToken)
    {
        try
        {
            return await _processRunner.RunAsync(binaryPath, arguments, timeout, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new SubtitleProviderException(SubtitleErrorCode.Timeout, $"yt-dlp {step} timed out.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new SubtitleProviderException(
                SubtitleErrorCode.ExternalToolFailed,
                $"yt-dlp {step} failed to start or complete. {DescribeProcessFailure(binaryPath, ex)}",
                ex);
        }
    }

    private static string DescribeProcessFailure(string binaryPath, Exception exception)
    {
        return $"Binary '{binaryPath}'. Cause: {GetInnermostMessage(exception)}";
    }

    private static string GetInnermostMessage(Exception exception)
    {
        var current = exception;
        while (current.InnerException is not null)
        {
            current = current.InnerException;
        }

        return current.Message;
    }

    private static void EnsureYtDlpSucceeded(ProcessExecutionResult result, string combinedOutput, string step)
    {
        if (result.TimedOut)
        {
            throw new SubtitleProviderException(SubtitleErrorCode.Timeout, $"yt-dlp {step} timed out.");
        }

        if (result.ExitCode != 0)
        {
            var code = YtDlpErrorClassifier.Classify(combinedOutput);
            throw new SubtitleProviderException(code, $"yt-dlp {step} exited with code {result.ExitCode}.");
        }
    }

    private static string CombineToolOutput(ProcessExecutionResult result)
    {
        return string.Join(
            Environment.NewLine,
            new[] { result.StandardOutput, result.StandardError }
                .Where(static value => !string.IsNullOrWhiteSpace(value)));
    }

    private static string? FindSubtitleFile(string tempDir)
    {
        var srv1 = Directory
            .EnumerateFiles(tempDir, "*.srv1", SearchOption.AllDirectories)
            .FirstOrDefault();

        if (srv1 is not null)
        {
            return srv1;
        }

        return Directory
            .EnumerateFiles(tempDir, "*.xml", SearchOption.AllDirectories)
            .FirstOrDefault();
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup. It is safe to leave temp files for OS cleanup.
        }
    }

    private static string? TrimForLog(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        return value.Length <= 1200 ? value : value[..1200];
    }
}
