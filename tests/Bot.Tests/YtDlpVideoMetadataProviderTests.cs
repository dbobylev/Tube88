using Bot.Subtitles;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Bot.Tests;

public sealed class YtDlpVideoMetadataProviderTests
{
    [Theory]
    [InlineData("""{"title":"Ролик","channel":"Канал","uploader":"Автор"}""", "Ролик", "Канал")]
    [InlineData("""{"title":"Ролик","channel":" ","uploader":"Автор"}""", "Ролик", "Автор")]
    [InlineData("""{"channel":"Канал"}""", null, "Канал")]
    [InlineData("invalid JSON", null, null)]
    public async Task GetAsync_ReadsAvailableNames(string json, string? videoTitle, string? channelTitle)
    {
        var result = await GetAsync(new(0, json, string.Empty, false));

        Assert.Equal(new YoutubeVideoMetadata(videoTitle, channelTitle), result);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task GetAsync_ReturnsMissingNamesWhenProcessFails(int exitCode, bool timedOut)
    {
        var result = await GetAsync(new(exitCode, """{"title":"Ролик"}""", string.Empty, timedOut));

        Assert.Equal(new YoutubeVideoMetadata(null, null), result);
    }

    private static async Task<YoutubeVideoMetadata> GetAsync(ProcessExecutionResult processResult)
    {
        var runner = new TestProcessRunner(processResult);
        var provider = new YtDlpVideoMetadataProvider(runner, Options.Create(new YtDlpOptions { BinaryPath = "test-yt-dlp" }),
            NullLogger<YtDlpVideoMetadataProvider>.Instance);

        var result = await provider.GetAsync("dQw4w9WgXcQ", CancellationToken.None);

        Assert.Equal(1, runner.Calls);
        return result;
    }

    private sealed class TestProcessRunner(ProcessExecutionResult result) : IExternalProcessRunner
    {
        public int Calls { get; private set; }

        public Task<ProcessExecutionResult> RunAsync(
            string fileName, IReadOnlyList<string> arguments, TimeSpan timeout,
            CancellationToken cancellationToken, string? standardInput = null)
        {
            Calls++;
            Assert.Equal("test-yt-dlp", fileName);
            Assert.Equal(TimeSpan.FromSeconds(8), timeout);
            Assert.Contains("--dump-single-json", arguments);
            Assert.Contains("--skip-download", arguments);
            Assert.Contains("--no-playlist", arguments);
            Assert.Equal("https://www.youtube.com/watch?v=dQw4w9WgXcQ", arguments[^1]);
            return Task.FromResult(result);
        }
    }
}
