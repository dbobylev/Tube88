using Bot.Subtitles;

namespace Bot.Tests;

public sealed class YtDlpErrorClassifierTests
{
    [Theory]
    [InlineData("ERROR: There are no subtitles for the requested languages")]
    [InlineData("WARNING: automatic captions not available")]
    [InlineData("ERROR: no automatic captions")]
    [InlineData("ERROR: did not match any subtitles")]
    public void Classify_ReturnsNoSubtitles_ForSubtitleAbsenceMessages(string output)
    {
        var code = YtDlpErrorClassifier.Classify(output);

        Assert.Equal(SubtitleErrorCode.NoSubtitles, code);
    }

    [Theory]
    [InlineData("ERROR: Video unavailable")]
    [InlineData("ERROR: Private video")]
    [InlineData("ERROR: This video is unavailable in your country")]
    public void Classify_ReturnsVideoUnavailable_ForAvailabilityMessages(string output)
    {
        var code = YtDlpErrorClassifier.Classify(output);

        Assert.Equal(SubtitleErrorCode.VideoUnavailable, code);
    }

    [Fact]
    public void Classify_ReturnsExternalToolFailed_ForUnknownErrors()
    {
        var code = YtDlpErrorClassifier.Classify("ERROR: Unable to extract API data");

        Assert.Equal(SubtitleErrorCode.ExternalToolFailed, code);
    }
}
