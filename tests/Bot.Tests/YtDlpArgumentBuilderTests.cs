using Bot.Subtitles;

namespace Bot.Tests;

public sealed class YtDlpArgumentBuilderTests
{
    [Fact]
    public void Build_ProducesExpectedArguments()
    {
        var args = YtDlpArgumentBuilder.Build(
            videoUrl: "https://www.youtube.com/watch?v=abc123",
            outputTemplate: "/tmp/%(id)s.%(ext)s",
            preferredLanguages: ["ru.*", "en.*", "*"]);

        Assert.Equal(
            [
                "--skip-download",
                "--write-auto-subs",
                "--js-runtimes",
                "node",
                "--sub-langs",
                "all",
                "--sub-format",
                "srv1",
                "--output",
                "/tmp/%(id)s.%(ext)s",
                "https://www.youtube.com/watch?v=abc123"
            ],
            args);
    }

    [Fact]
    public void Build_UsesWildcardLanguage_WhenPreferencesAreEmpty()
    {
        var args = YtDlpArgumentBuilder.Build(
            videoUrl: "https://youtu.be/abc123",
            outputTemplate: "/tmp/%(id)s.%(ext)s",
            preferredLanguages: []);

        var index = Array.IndexOf(args.ToArray(), "--sub-langs");

        Assert.True(index >= 0);
        Assert.Equal("all", args[index + 1]);
    }
}
