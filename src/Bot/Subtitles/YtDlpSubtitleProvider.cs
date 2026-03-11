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

    public async Task<SubtitleResult> GetAutoSubtitlesAsync(string videoUrl, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(videoUrl))
        {
            throw new ArgumentException("Video URL is required.", nameof(videoUrl));
        }

        var traceId = Guid.NewGuid().ToString("N");
        var options = _options.Value;
        var timeout = TimeSpan.FromSeconds(options.TimeoutSeconds <= 0 ? 120 : options.TimeoutSeconds);
        var tempDir = Path.Combine(Path.GetTempPath(), $"yt-dlp-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        ProcessExecutionResult? processResult = null;

        try
        {
            var outputTemplate = Path.Combine(tempDir, "%(id)s.%(ext)s");
            var args = YtDlpArgumentBuilder.Build(videoUrl, outputTemplate, options.PreferredLanguages);

            await _traceLogger.InfoAsync(
                component: Component,
                message: "yt_dlp_started",
                traceId: traceId,
                details: new
                {
                    options.BinaryPath,
                    timeoutSeconds = timeout.TotalSeconds,
                    options.PreferredLanguages
                },
                cancellationToken: cancellationToken);

            try
            {
                processResult = await _processRunner.RunAsync(options.BinaryPath, args, timeout, cancellationToken);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new SubtitleProviderException(SubtitleErrorCode.Timeout, "yt-dlp execution timed out.");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new SubtitleProviderException(
                    SubtitleErrorCode.ExternalToolFailed,
                    "yt-dlp execution failed to start or complete.",
                    ex);
            }

            var result = processResult;
            if (result is null)
            {
                throw new SubtitleProviderException(
                    SubtitleErrorCode.ExternalToolFailed,
                    "yt-dlp execution did not return process result.");
            }

            var combinedOutput = $"{result.StandardError}\n{result.StandardOutput}";
            if (result.TimedOut)
            {
                throw new SubtitleProviderException(SubtitleErrorCode.Timeout, "yt-dlp execution timed out.");
            }

            if (result.ExitCode != 0)
            {
                var code = YtDlpErrorClassifier.Classify(combinedOutput);
                throw new SubtitleProviderException(
                    code,
                    $"yt-dlp exited with code {result.ExitCode}.");
            }

            var subtitleFile = FindSubtitleFile(tempDir);
            if (subtitleFile is null)
            {
                var classified = YtDlpErrorClassifier.Classify(combinedOutput);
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
                    result.ExitCode,
                    subtitleFile = Path.GetFileName(subtitleFile),
                    parsed.Language,
                    subtitleLength = parsed.Text.Length,
                    stdOut = TrimForLog(result.StandardOutput),
                    stdErr = TrimForLog(result.StandardError)
                },
                cancellationToken: cancellationToken);

            return new SubtitleResult(
                Text: parsed.Text,
                Language: parsed.Language,
                Source: "auto",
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
                    videoUrl,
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
