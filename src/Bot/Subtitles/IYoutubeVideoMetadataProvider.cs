namespace Bot.Subtitles;

public interface IYoutubeVideoMetadataProvider
{
    Task<YoutubeVideoMetadata> GetAsync(string videoId, CancellationToken cancellationToken);
}

public sealed record YoutubeVideoMetadata(string? VideoTitle, string? ChannelTitle);
