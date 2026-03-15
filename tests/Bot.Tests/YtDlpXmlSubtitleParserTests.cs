using Bot.Subtitles;

namespace Bot.Tests;

public sealed class YtDlpXmlSubtitleParserTests
{
    [Fact]
    public void Parse_ExtractsNarrativeTextInOrder()
    {
        const string xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <transcript lang="en">
              <text start="0.0" dur="1.0">Hello &amp;amp; welcome</text>
              <text start="1.0" dur="1.0">&lt;i&gt;to&lt;/i&gt; the show</text>
              <text start="2.0" dur="1.0">final line</text>
            </transcript>
            """;

        var result = YtDlpXmlSubtitleParser.Parse(xml);

        Assert.Equal("en", result.Language);
        Assert.Equal(
            "Hello & welcome" + Environment.NewLine + "to the show" + Environment.NewLine + "final line",
            result.Text);
    }

    [Fact]
    public void Parse_ThrowsNoSubtitles_WhenNoNarrativeText()
    {
        const string xml = """
            <transcript lang="ru">
            </transcript>
            """;

        var ex = Assert.Throws<SubtitleProviderException>(() => YtDlpXmlSubtitleParser.Parse(xml));

        Assert.Equal(SubtitleErrorCode.NoSubtitles, ex.Code);
    }

    [Fact]
    public void Parse_ThrowsExternalToolFailed_WhenXmlIsInvalid()
    {
        const string xml = "<transcript><text>broken";

        var ex = Assert.Throws<SubtitleProviderException>(() => YtDlpXmlSubtitleParser.Parse(xml));

        Assert.Equal(SubtitleErrorCode.ExternalToolFailed, ex.Code);
    }
}
