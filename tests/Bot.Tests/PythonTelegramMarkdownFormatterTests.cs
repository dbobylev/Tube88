using System.Text.Json;
using Bot.Subtitles;
using Bot.Telegram;
using Microsoft.Extensions.Options;

namespace Bot.Tests;

public sealed class PythonTelegramMarkdownFormatterTests
{
    [Fact]
    public async Task FormatAsync_SendsExpectedPayload_AndReturnsSingleChunk()
    {
        var scriptPath = OperatingSystem.IsWindows()
            ? "C:\\tools\\telegram_markdown_formatter.py"
            : "/tmp/telegram_markdown_formatter.py";

        var processRunner = new TestProcessRunner((fileName, arguments, timeout, cancellationToken, standardInput) =>
        {
            Assert.Equal("python3", fileName);
            Assert.Equal(["-X", "utf8", scriptPath], arguments);
            Assert.Equal(TimeSpan.FromSeconds(15), timeout);

            using var document = JsonDocument.Parse(standardInput!);
            Assert.Equal("**hello**", document.RootElement.GetProperty("markdown").GetString());
            Assert.Equal(1234, document.RootElement.GetProperty("max_utf16_len").GetInt32());

            return new ProcessExecutionResult(
                ExitCode: 0,
                StandardOutput: """{"chunks":["*hello*"]}""",
                StandardError: string.Empty,
                TimedOut: false);
        });

        var formatter = CreateFormatter(processRunner, scriptPath: scriptPath, timeoutSeconds: 15);

        var chunks = await formatter.FormatAsync("**hello**", 1234, CancellationToken.None);

        var chunk = Assert.Single(chunks);
        Assert.Equal("*hello*", chunk);
    }

    [Fact]
    public async Task FormatAsync_ReturnsMultipleChunks()
    {
        var processRunner = new TestProcessRunner((_, _, _, _, _) =>
            new ProcessExecutionResult(
                ExitCode: 0,
                StandardOutput: """{"chunks":["first","second"]}""",
                StandardError: string.Empty,
                TimedOut: false));

        var formatter = CreateFormatter(processRunner);

        var chunks = await formatter.FormatAsync("hello", 10, CancellationToken.None);

        Assert.Equal(["first", "second"], chunks);
    }

    [Fact]
    public async Task FormatAsync_ThrowsWhenProcessExitsWithError()
    {
        var processRunner = new TestProcessRunner((_, _, _, _, _) =>
            new ProcessExecutionResult(
                ExitCode: 5,
                StandardOutput: string.Empty,
                StandardError: "formatter exploded",
                TimedOut: false));

        var formatter = CreateFormatter(processRunner);

        var ex = await Assert.ThrowsAsync<TelegramMarkdownFormattingException>(() =>
            formatter.FormatAsync("hello", 10, CancellationToken.None));

        Assert.Contains("code 5", ex.Message, StringComparison.Ordinal);
        Assert.Contains("formatter exploded", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FormatAsync_ThrowsWhenFormatterReturnsInvalidJson()
    {
        var processRunner = new TestProcessRunner((_, _, _, _, _) =>
            new ProcessExecutionResult(
                ExitCode: 0,
                StandardOutput: "not-json",
                StandardError: string.Empty,
                TimedOut: false));

        var formatter = CreateFormatter(processRunner);

        await Assert.ThrowsAsync<TelegramMarkdownFormattingException>(() =>
            formatter.FormatAsync("hello", 10, CancellationToken.None));
    }

    [Fact]
    public async Task FormatAsync_ThrowsWhenFormatterTimesOut()
    {
        var processRunner = new TestProcessRunner((_, _, _, _, _) =>
            new ProcessExecutionResult(
                ExitCode: 0,
                StandardOutput: string.Empty,
                StandardError: string.Empty,
                TimedOut: true));

        var formatter = CreateFormatter(processRunner);

        var ex = await Assert.ThrowsAsync<TelegramMarkdownFormattingException>(() =>
            formatter.FormatAsync("hello", 10, CancellationToken.None));

        Assert.Contains("timed out", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FormatAsync_PropagatesCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var processRunner = new TestProcessRunner((_, _, _, token, _) =>
        {
            Assert.True(token.IsCancellationRequested);
            throw new OperationCanceledException(token);
        });

        var formatter = CreateFormatter(processRunner);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            formatter.FormatAsync("hello", 10, cancellation.Token));
    }

    [Fact]
    public async Task FormatAsync_IncludesStartFailureReason_WhenFormatterFailsToLaunch()
    {
        var processRunner = new TestProcessRunner((_, _, _, _, _) =>
            throw new InvalidOperationException("python3 not found"));

        var formatter = CreateFormatter(processRunner);

        var ex = await Assert.ThrowsAsync<TelegramMarkdownFormattingException>(() =>
            formatter.FormatAsync("hello", 10, CancellationToken.None));

        Assert.Contains("failed to start", ex.Message, StringComparison.Ordinal);
        Assert.Contains("python3 not found", ex.Message, StringComparison.Ordinal);
        Assert.Equal("python3 not found", ex.InnerException?.Message);
    }

    private static PythonTelegramMarkdownFormatter CreateFormatter(
        IExternalProcessRunner processRunner,
        string? scriptPath = null,
        int timeoutSeconds = 30)
    {
        return new PythonTelegramMarkdownFormatter(
            processRunner,
            Options.Create(new TelegramFormattingOptions
            {
                PythonBinaryPath = "python3",
                ScriptPath = scriptPath
                    ?? (OperatingSystem.IsWindows()
                        ? "C:\\tools\\telegram_markdown_formatter.py"
                        : "/tmp/telegram_markdown_formatter.py"),
                TimeoutSeconds = timeoutSeconds
            }));
    }

    private sealed class TestProcessRunner : IExternalProcessRunner
    {
        private readonly Func<string, IReadOnlyList<string>, TimeSpan, CancellationToken, string?, ProcessExecutionResult> _handler;

        public TestProcessRunner(Func<string, IReadOnlyList<string>, TimeSpan, CancellationToken, string?, ProcessExecutionResult> handler)
        {
            _handler = handler;
        }

        public Task<ProcessExecutionResult> RunAsync(
            string fileName,
            IReadOnlyList<string> arguments,
            TimeSpan timeout,
            CancellationToken cancellationToken,
            string? standardInput = null)
        {
            return Task.FromResult(_handler(fileName, arguments, timeout, cancellationToken, standardInput));
        }
    }
}
