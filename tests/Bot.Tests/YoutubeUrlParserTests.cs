using Bot;

namespace Bot.Tests;

public sealed class YoutubeUrlParserTests
{
    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/shorts/dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/embed/dQw4w9WgXcQ", "dQw4w9WgXcQ")]
    public void TryExtractVideoId_ReturnsTrue_ForValidUrls(string url, string expectedVideoId)
    {
        var ok = YoutubeUrlParser.TryExtractVideoId(url, out var videoId);

        Assert.True(ok);
        Assert.Equal(expectedVideoId, videoId);
    }

    [Theory]
    [InlineData("not-an-url")]
    [InlineData("https://example.com/watch?v=dQw4w9WgXcQ")]
    [InlineData("https://www.youtube.com/watch?v=invalid")]
    public void TryExtractVideoId_ReturnsFalse_ForInvalidUrls(string url)
    {
        var ok = YoutubeUrlParser.TryExtractVideoId(url, out var videoId);

        Assert.False(ok);
        Assert.Equal(string.Empty, videoId);
    }
}
