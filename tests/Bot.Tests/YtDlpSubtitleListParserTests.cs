using Bot.Subtitles;

namespace Bot.Tests;

public sealed class YtDlpSubtitleListParserTests
{
    [Fact]
    public void SelectOriginalSubtitle_SelectsRuOrigSelector()
    {
        const string output = """
            [info] Available automatic captions for j6O66lMpqzs:
            Language    Name                  Formats
            ru          Russian               vtt, srt, ttml, srv3, srv2, srv1, json3
            ru-orig     Russian (Original)    vtt, srt, ttml, srv3, srv2, srv1, json3
            en          English               vtt, srt, ttml, srv3, srv2, srv1, json3
            """;

        var selection = YtDlpSubtitleListParser.SelectOriginalSubtitle(output);

        Assert.NotNull(selection);
        Assert.Equal("ru-orig", selection.Selector);
        Assert.Equal("ru", selection.BaseLanguage);
    }

    [Fact]
    public void SelectOriginalSubtitle_SelectsEnOrigSelector()
    {
        const string output = """
            [info] Available automatic captions for abc123:
            Language    Name                  Formats
            ru          Russian               vtt, srt, ttml, srv3, srv2, srv1, json3
            en-orig     English (Original)    vtt, srt, ttml, srv3, srv2, srv1, json3
            es          Spanish               vtt, srt, ttml, srv3, srv2, srv1, json3
            """;

        var selection = YtDlpSubtitleListParser.SelectOriginalSubtitle(output);

        Assert.NotNull(selection);
        Assert.Equal("en-orig", selection.Selector);
        Assert.Equal("en", selection.BaseLanguage);
    }

    [Fact]
    public void SelectOriginalSubtitle_SupportsOriginalMarkerInDescription()
    {
        const string output = """
            [info] Available automatic captions for abc123:
            Language    Name                  Formats
            en          English (Original)    vtt, srt, srv1
            ru          Russian               vtt, srt, srv1
            """;

        var selection = YtDlpSubtitleListParser.SelectOriginalSubtitle(output);

        Assert.NotNull(selection);
        Assert.Equal("en", selection.Selector);
        Assert.Equal("en", selection.BaseLanguage);
    }

    [Fact]
    public void SelectOriginalSubtitle_ReturnsNull_WhenOriginalTrackIsMissing()
    {
        const string output = """
            [info] Available automatic captions for abc123:
            Language    Name       Formats
            ru          Russian    vtt, srv1
            en          English    vtt, srv1
            """;

        var selection = YtDlpSubtitleListParser.SelectOriginalSubtitle(output);

        Assert.Null(selection);
    }

    [Fact]
    public void SelectOriginalSubtitle_IgnoresManualSubtitleSection_WhenAutomaticCaptionsArePresent()
    {
        const string output = """
            [info] Available subtitles for abc123:
            Language    Name                  Formats
            ru          Russian (Original)    vtt, srv1

            [info] Available automatic captions for abc123:
            Language    Name       Formats
            en          English    vtt, srv1
            """;

        var selection = YtDlpSubtitleListParser.SelectOriginalSubtitle(output);

        Assert.Null(selection);
    }
}
