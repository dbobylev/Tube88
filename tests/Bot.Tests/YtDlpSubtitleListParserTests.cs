using Bot.Subtitles;

namespace Bot.Tests;

public sealed class YtDlpSubtitleListParserTests
{
    [Fact]
    public void SelectBestSubtitle_SelectsRuOrigSelector()
    {
        const string output = """
            [info] Available automatic captions for j6O66lMpqzs:
            Language    Name                  Formats
            ru          Russian               vtt, srt, ttml, srv3, srv2, srv1, json3
            ru-orig     Russian (Original)    vtt, srt, ttml, srv3, srv2, srv1, json3
            en          English               vtt, srt, ttml, srv3, srv2, srv1, json3
            """;

        var selection = YtDlpSubtitleListParser.SelectBestSubtitle(output);

        Assert.NotNull(selection);
        Assert.Equal("ru-orig", selection.Selector);
        Assert.Equal("ru", selection.BaseLanguage);
        Assert.Equal("auto", selection.Source);
    }

    [Fact]
    public void SelectBestSubtitle_SelectsEnOrigSelector()
    {
        const string output = """
            [info] Available automatic captions for abc123:
            Language    Name                  Formats
            ru          Russian               vtt, srt, ttml, srv3, srv2, srv1, json3
            en-orig     English (Original)    vtt, srt, ttml, srv3, srv2, srv1, json3
            es          Spanish               vtt, srt, ttml, srv3, srv2, srv1, json3
            """;

        var selection = YtDlpSubtitleListParser.SelectBestSubtitle(output);

        Assert.NotNull(selection);
        Assert.Equal("en-orig", selection.Selector);
        Assert.Equal("en", selection.BaseLanguage);
        Assert.Equal("auto", selection.Source);
    }

    [Fact]
    public void SelectBestSubtitle_SupportsOriginalMarkerInDescription()
    {
        const string output = """
            [info] Available automatic captions for abc123:
            Language    Name                  Formats
            en          English (Original)    vtt, srt, srv1
            ru          Russian               vtt, srt, srv1
            """;

        var selection = YtDlpSubtitleListParser.SelectBestSubtitle(output);

        Assert.NotNull(selection);
        Assert.Equal("en", selection.Selector);
        Assert.Equal("en", selection.BaseLanguage);
        Assert.Equal("auto", selection.Source);
    }

    [Fact]
    public void SelectBestSubtitle_FallsBackToRuManualSubtitle()
    {
        const string output = """
            [info] Available automatic captions for manualFallbackVideo:
            Language      Name                                               Formats
            ab-en-US      Abkhazian from English (United States)             vtt, srt, ttml, srv3, srv2, srv1, json3
            wo-ru         Wolof from Russian                                 vtt, srt, ttml, srv3, srv2, srv1, json3

            [info] Available subtitles for manualFallbackVideo:
            Language Name                    Formats
            en-US    English (United States) vtt, srt, ttml, srv3, srv2, srv1, json3
            fr-CA    French (Canada)         vtt, srt, ttml, srv3, srv2, srv1, json3
            de-DE    German (Germany)        vtt, srt, ttml, srv3, srv2, srv1, json3
            ru       Russian                 vtt, srt, ttml, srv3, srv2, srv1, json3
            """;

        var selection = YtDlpSubtitleListParser.SelectBestSubtitle(output);

        Assert.NotNull(selection);
        Assert.Equal("ru", selection.Selector);
        Assert.Equal("ru", selection.BaseLanguage);
        Assert.Equal("manual", selection.Source);
    }

    [Fact]
    public void SelectBestSubtitle_FallsBackToEnManualSubtitle()
    {
        const string output = """
            [info] Available subtitles for abc123:
            Language Name                    Formats
            fr-CA    French (Canada)         vtt, srv1
            en-US    English (United States) vtt, srv1
            de-DE    German (Germany)        vtt, srv1
            """;

        var selection = YtDlpSubtitleListParser.SelectBestSubtitle(output);

        Assert.NotNull(selection);
        Assert.Equal("en-US", selection.Selector);
        Assert.Equal("en-US", selection.BaseLanguage);
        Assert.Equal("manual", selection.Source);
    }

    [Fact]
    public void SelectBestSubtitle_FallsBackToFirstManualSubtitle()
    {
        const string output = """
            [info] Available subtitles for abc123:
            Language Name             Formats
            fr-CA    French (Canada)  vtt, srv1
            de-DE    German (Germany) vtt, srv1
            """;

        var selection = YtDlpSubtitleListParser.SelectBestSubtitle(output);

        Assert.NotNull(selection);
        Assert.Equal("fr-CA", selection.Selector);
        Assert.Equal("fr-CA", selection.BaseLanguage);
        Assert.Equal("manual", selection.Source);
    }

    [Fact]
    public void SelectBestSubtitle_FallsBackToRuAutoSubtitle_WhenManualBlockIsMissing()
    {
        const string output = """
            [info] Available automatic captions for abc123:
            Language Name    Formats
            fr       French  vtt, srv1
            ru-RU    Russian vtt, srv1
            en-US    English vtt, srv1
            """;

        var selection = YtDlpSubtitleListParser.SelectBestSubtitle(output);

        Assert.NotNull(selection);
        Assert.Equal("ru-RU", selection.Selector);
        Assert.Equal("ru-RU", selection.BaseLanguage);
        Assert.Equal("auto", selection.Source);
    }

    [Fact]
    public void SelectBestSubtitle_FallsBackToEnAutoSubtitle_WhenRuIsMissing()
    {
        const string output = """
            [info] Available automatic captions for abc123:
            Language Name    Formats
            fr       French  vtt, srv1
            en-US    English vtt, srv1
            de-DE    German  vtt, srv1
            """;

        var selection = YtDlpSubtitleListParser.SelectBestSubtitle(output);

        Assert.NotNull(selection);
        Assert.Equal("en-US", selection.Selector);
        Assert.Equal("en-US", selection.BaseLanguage);
        Assert.Equal("auto", selection.Source);
    }

    [Fact]
    public void SelectBestSubtitle_FallsBackToFirstAutoSubtitle()
    {
        const string output = """
            [info] Available automatic captions for abc123:
            Language Name    Formats
            fr       French  vtt, srv1
            de-DE    German  vtt, srv1
            """;

        var selection = YtDlpSubtitleListParser.SelectBestSubtitle(output);

        Assert.NotNull(selection);
        Assert.Equal("fr", selection.Selector);
        Assert.Equal("fr", selection.BaseLanguage);
        Assert.Equal("auto", selection.Source);
    }

    [Fact]
    public void SelectBestSubtitle_ReturnsNull_WhenTracksAreMissing()
    {
        const string output = """
            [info] Available automatic captions for abc123:
            Language    Name       Formats
            """;

        var selection = YtDlpSubtitleListParser.SelectBestSubtitle(output);

        Assert.Null(selection);
    }
}
