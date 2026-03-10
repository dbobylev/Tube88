namespace Bot.Subtitles;

public interface ISubtitleProvider
{
    Task<SubtitleResult> GetAutoSubtitlesAsync(string videoUrl, CancellationToken cancellationToken);
}
