using Bot.Subtitles;

namespace Bot.Tests;

public sealed class YtDlpArgumentBuilderTests
{
    [Fact]
    public void BuildListSubtitles_ProducesExpectedArguments()
    {
        var args = YtDlpArgumentBuilder.BuildListSubtitles("https://www.youtube.com/watch?v=abc123");

        Assert.Equal(
            [
                "--list-subs",
                "--js-runtimes",
                "node",
                "https://www.youtube.com/watch?v=abc123"
            ],
            args);
    }

    [Fact]
    public void BuildDownload_UsesExactSubtitleSelector()
    {
        var args = YtDlpArgumentBuilder.BuildDownload(
            videoUrl: "https://youtu.be/abc123",
            outputTemplate: "/tmp/%(id)s.%(ext)s",
            subtitleSelector: "ru-orig");

        Assert.Equal(
            [
                "--skip-download",
                "--write-auto-subs",
                "--js-runtimes",
                "node",
                "--sub-langs",
                "ru-orig",
                "--sub-format",
                "srv1",
                "--output",
                "/tmp/%(id)s.%(ext)s",
                "https://youtu.be/abc123"
            ],
            args);
    }
}
