using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bot.Subtitles;

public sealed class YtDlpVideoMetadataProvider(
    IExternalProcessRunner processRunner,
    IOptions<YtDlpOptions> options,
    ILogger<YtDlpVideoMetadataProvider> logger) : IYoutubeVideoMetadataProvider
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(8);

    public async Task<YoutubeVideoMetadata> GetAsync(string videoId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            var result = await processRunner.RunAsync(
                options.Value.BinaryPath,
                ["--dump-single-json", "--skip-download", "--no-playlist", "--js-runtimes", "node",
                    YoutubeUrlParser.BuildWatchUrl(videoId)],
                Timeout,
                cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();
            if (result.TimedOut || result.ExitCode != 0)
            {
                logger.LogWarning("YouTube metadata lookup failed for {VideoId} (timeout: {TimedOut}, exit code: {ExitCode})",
                    videoId, result.TimedOut, result.ExitCode);
                return new(null, null);
            }

            using var document = JsonDocument.Parse(result.StandardOutput);
            var metadata = document.RootElement;
            return new(GetTitle(metadata, "title"), GetTitle(metadata, "channel") ?? GetTitle(metadata, "uploader"));
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or JsonException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            logger.LogWarning("YouTube metadata lookup failed for {VideoId} ({ErrorType})", videoId, ex.GetType().Name);
            return new(null, null);
        }
    }

    private static string? GetTitle(JsonElement metadata, string property)
    {
        if (metadata.ValueKind != JsonValueKind.Object ||
            !metadata.TryGetProperty(property, out var value) ||
            value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var title = value.GetString()?.Replace("\0", string.Empty);
        return title is not null && title.Any(character => !char.IsWhiteSpace(character) && !char.IsControl(character))
            ? title
            : null;
    }
}
