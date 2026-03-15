namespace Bot.Subtitles;

public interface ISubtitleProvider
{
    Task<SubtitleResult> GetAutoSubtitlesAsync(
        string videoUrl,
        string traceId,
        CancellationToken cancellationToken);
}
