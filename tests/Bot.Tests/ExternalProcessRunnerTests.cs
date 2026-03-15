using Bot.Subtitles;

namespace Bot.Tests;

public sealed class ExternalProcessRunnerTests
{
    [Fact]
    public async Task RunAsync_StartsProcessWithoutRedirectedStandardInput()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var runner = new ExternalProcessRunner();

        var result = await runner.RunAsync(
            "/bin/sh",
            ["-c", "printf hello"],
            TimeSpan.FromSeconds(5),
            CancellationToken.None);

        Assert.False(result.TimedOut);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("hello", result.StandardOutput);
        Assert.Equal(string.Empty, result.StandardError);
    }

    [Fact]
    public async Task RunAsync_WritesStandardInputWithoutUtf8Bom()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var runner = new ExternalProcessRunner();

        var result = await runner.RunAsync(
            "/bin/sh",
            ["-c", "od -An -t x1"],
            TimeSpan.FromSeconds(5),
            CancellationToken.None,
            """{"markdown":"hello"}""");

        Assert.False(result.TimedOut);
        Assert.Equal(0, result.ExitCode);

        var bytes = result.StandardOutput.Split(
            (char[]?)null,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        Assert.True(bytes.Length >= 2, "Expected od to return at least two bytes.");
        Assert.Equal("7b", bytes[0]);
        Assert.Equal("22", bytes[1]);
    }
}
