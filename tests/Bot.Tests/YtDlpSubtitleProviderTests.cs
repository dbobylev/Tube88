using Bot.Logging;
using Bot.Subtitles;
using Microsoft.Extensions.Options;

namespace Bot.Tests;

public sealed class YtDlpSubtitleProviderTests
{
    [Fact]
    public async Task GetAutoSubtitlesAsync_ListsSubtitlesThenDownloadsSelectedOriginalTrack()
    {
        const string videoUrl = "https://www.youtube.com/watch?v=j6O66lMpqzs";
        var traceLogger = new TestTraceLogger();
        var processRunner = new TestProcessRunner(
            args =>
            {
                Assert.Contains("--list-subs", args);
                return new ProcessExecutionResult(
                    ExitCode: 0,
                    StandardOutput: string.Empty,
                    StandardError:
                    """
                    [info] Available automatic captions for j6O66lMpqzs:
                    Language    Name                  Formats
                    ru          Russian               vtt, srt, ttml, srv3, srv2, srv1, json3
                    ru-orig     Russian (Original)    vtt, srt, ttml, srv3, srv2, srv1, json3
                    en          English               vtt, srt, ttml, srv3, srv2, srv1, json3
                    """,
                    TimedOut: false);
            },
            args =>
            {
                Assert.Contains("--write-auto-subs", args);
                Assert.Equal("ru-orig", GetArgumentValue(args, "--sub-langs"));

                var outputTemplate = GetArgumentValue(args, "--output");
                var outputDir = Path.GetDirectoryName(outputTemplate)!;
                File.WriteAllText(
                    Path.Combine(outputDir, "downloaded.ru-orig.srv1"),
                    """
                    <transcript lang="ru">
                      <text start="0.0" dur="1.0">Привет</text>
                      <text start="1.0" dur="1.0">мир</text>
                    </transcript>
                    """);

                return new ProcessExecutionResult(
                    ExitCode: 0,
                    StandardOutput: "download complete",
                    StandardError: string.Empty,
                    TimedOut: false);
            });

        var provider = CreateProvider(processRunner, traceLogger);

        var result = await provider.GetAutoSubtitlesAsync(videoUrl, "trace-123", CancellationToken.None);

        Assert.Equal("Привет" + Environment.NewLine + "мир", result.Text);
        Assert.Equal("ru", result.Language);
        Assert.Equal("auto", result.Source);
        Assert.NotNull(result.RawXml);

        Assert.Equal(2, processRunner.Calls.Count);
        Assert.Equal(["--list-subs", "--js-runtimes", "node", videoUrl], processRunner.Calls[0].Arguments);
        Assert.Contains(traceLogger.Entries, entry => entry.Level == "INFO" && entry.Message == "yt_dlp_list_subs_started");
        Assert.Contains(traceLogger.Entries, entry => entry.Level == "INFO" && entry.Message == "yt_dlp_list_subs_completed");
        Assert.Contains(traceLogger.Entries, entry => entry.Level == "INFO" && entry.Message == "yt_dlp_subtitle_selected");
        Assert.Contains(traceLogger.Entries, entry => entry.Level == "INFO" && entry.Message == "yt_dlp_started");
        Assert.Contains(traceLogger.Entries, entry => entry.Level == "INFO" && entry.Message == "yt_dlp_completed");
    }

    [Fact]
    public async Task GetAutoSubtitlesAsync_DownloadsSelectedManualTrack()
    {
        const string videoUrl = "https://www.youtube.com/watch?v=manualFallbackVideo";
        var traceLogger = new TestTraceLogger();
        var processRunner = new TestProcessRunner(
            args =>
            {
                Assert.Contains("--list-subs", args);
                return new ProcessExecutionResult(
                    ExitCode: 0,
                    StandardOutput:
                    """
                    [info] Available automatic captions for manualFallbackVideo:
                    Language      Name                                               Formats
                    ab-en-US      Abkhazian from English (United States)             vtt, srt, ttml, srv3, srv2, srv1, json3
                    wo-ru         Wolof from Russian                                 vtt, srt, ttml, srv3, srv2, srv1, json3

                    [info] Available subtitles for manualFallbackVideo:
                    Language Name                    Formats
                    en-US    English (United States) vtt, srt, ttml, srv3, srv2, srv1, json3
                    fr-CA    French (Canada)         vtt, srt, ttml, srv3, srv2, srv1, json3
                    ru       Russian                 vtt, srt, ttml, srv3, srv2, srv1, json3
                    """,
                    StandardError: string.Empty,
                    TimedOut: false);
            },
            args =>
            {
                Assert.Contains("--write-subs", args);
                Assert.DoesNotContain("--write-auto-subs", args);
                Assert.Equal("ru", GetArgumentValue(args, "--sub-langs"));

                var outputTemplate = GetArgumentValue(args, "--output");
                var outputDir = Path.GetDirectoryName(outputTemplate)!;
                File.WriteAllText(
                    Path.Combine(outputDir, "downloaded.ru.srv1"),
                    """
                    <transcript lang="ru">
                      <text start="0.0" dur="1.0">Ручные</text>
                      <text start="1.0" dur="1.0">субтитры</text>
                    </transcript>
                    """);

                return new ProcessExecutionResult(
                    ExitCode: 0,
                    StandardOutput: "download complete",
                    StandardError: string.Empty,
                    TimedOut: false);
            });

        var provider = CreateProvider(processRunner, traceLogger);

        var result = await provider.GetAutoSubtitlesAsync(videoUrl, "trace-manual", CancellationToken.None);

        Assert.Equal("Ручные" + Environment.NewLine + "субтитры", result.Text);
        Assert.Equal("ru", result.Language);
        Assert.Equal("manual", result.Source);
        Assert.Equal(2, processRunner.Calls.Count);
        Assert.Contains(traceLogger.Entries, entry => entry.Level == "INFO" && entry.Message == "yt_dlp_subtitle_selected");
    }

    [Fact]
    public async Task GetAutoSubtitlesAsync_ThrowsNoSubtitles_WhenTracksAreMissing()
    {
        var traceLogger = new TestTraceLogger();
        var processRunner = new TestProcessRunner(args =>
        {
            Assert.Contains("--list-subs", args);
            return new ProcessExecutionResult(
                ExitCode: 0,
                StandardOutput:
                """
                [info] Available automatic captions for abc123:
                Language    Name       Formats
                """,
                StandardError: string.Empty,
                TimedOut: false);
        });

        var provider = CreateProvider(processRunner, traceLogger);

        var ex = await Assert.ThrowsAsync<SubtitleProviderException>(() =>
            provider.GetAutoSubtitlesAsync("https://youtu.be/abc123", "trace-missing", CancellationToken.None));

        Assert.Equal(SubtitleErrorCode.NoSubtitles, ex.Code);
        Assert.Equal("Subtitle track was not found.", ex.Message);
        Assert.Single(processRunner.Calls);
        Assert.Contains(traceLogger.Entries, entry => entry.Level == "ERROR" && entry.Message == "yt_dlp_failed");
    }

    [Fact]
    public async Task GetAutoSubtitlesAsync_IncludesStartFailureReason_WhenProcessFailsToStart()
    {
        var traceLogger = new TestTraceLogger();
        var processRunner = new TestProcessRunner(_ => throw new InvalidOperationException("No such file or directory"));
        var provider = CreateProvider(processRunner, traceLogger);

        var ex = await Assert.ThrowsAsync<SubtitleProviderException>(() =>
            provider.GetAutoSubtitlesAsync("https://youtu.be/abc123", "trace-start-failure", CancellationToken.None));

        Assert.Equal(SubtitleErrorCode.ExternalToolFailed, ex.Code);
        Assert.Contains("No such file or directory", ex.Message, StringComparison.Ordinal);
        Assert.Equal("No such file or directory", ex.InnerException?.Message);
        Assert.Single(processRunner.Calls);
        Assert.Contains(traceLogger.Entries, entry => entry.Level == "ERROR" && entry.Message == "yt_dlp_failed");
    }

    private static YtDlpSubtitleProvider CreateProvider(TestProcessRunner processRunner, TestTraceLogger traceLogger)
    {
        return new YtDlpSubtitleProvider(
            processRunner,
            Options.Create(new YtDlpOptions
            {
                BinaryPath = "yt-dlp",
                TimeoutSeconds = 30
            }),
            traceLogger);
    }

    private static string GetArgumentValue(IReadOnlyList<string> arguments, string optionName)
    {
        var index = Array.IndexOf(arguments.ToArray(), optionName);
        Assert.True(index >= 0);
        Assert.True(index + 1 < arguments.Count);
        return arguments[index + 1];
    }

    private sealed class TestProcessRunner : IExternalProcessRunner
    {
        private readonly Queue<Func<IReadOnlyList<string>, ProcessExecutionResult>> _steps;

        public TestProcessRunner(params Func<IReadOnlyList<string>, ProcessExecutionResult>[] steps)
        {
            _steps = new Queue<Func<IReadOnlyList<string>, ProcessExecutionResult>>(steps);
        }

        public List<ProcessCall> Calls { get; } = [];

        public Task<ProcessExecutionResult> RunAsync(
            string fileName,
            IReadOnlyList<string> arguments,
            TimeSpan timeout,
            CancellationToken cancellationToken,
            string? standardInput = null)
        {
            Calls.Add(new ProcessCall(fileName, arguments.ToArray(), timeout));

            Assert.NotEmpty(_steps);
            var step = _steps.Dequeue();
            return Task.FromResult(step(arguments));
        }
    }

    private sealed class TestTraceLogger : ITraceLogger
    {
        public List<TraceEntry> Entries { get; } = [];

        public Task InfoAsync(
            string component,
            string message,
            string? traceId = null,
            Guid? requestId = null,
            object? details = null,
            CancellationToken cancellationToken = default)
        {
            Entries.Add(new TraceEntry("INFO", component, message));
            return Task.CompletedTask;
        }

        public Task ErrorAsync(
            string component,
            string message,
            Exception exception,
            string? traceId = null,
            Guid? requestId = null,
            object? details = null,
            CancellationToken cancellationToken = default)
        {
            Entries.Add(new TraceEntry("ERROR", component, message));
            return Task.CompletedTask;
        }
    }

    private sealed record ProcessCall(string FileName, string[] Arguments, TimeSpan Timeout);
    private sealed record TraceEntry(string Level, string Component, string Message);
}
