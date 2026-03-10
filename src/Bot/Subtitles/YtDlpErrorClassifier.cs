namespace Bot.Subtitles;

public static class YtDlpErrorClassifier
{
    private static readonly string[] NoSubtitleMarkers =
    [
        "no subtitles",
        "did not match any subtitles",
        "automatic captions not available",
        "no automatic captions",
        "there are no subtitles"
    ];

    private static readonly string[] VideoUnavailableMarkers =
    [
        "video unavailable",
        "this video is unavailable",
        "private video",
        "private, and cannot be accessed",
        "has been removed by the uploader",
        "this video is not available",
        "geo-restricted",
        "not available in your country"
    ];

    public static SubtitleErrorCode Classify(string? toolOutput)
    {
        if (string.IsNullOrWhiteSpace(toolOutput))
        {
            return SubtitleErrorCode.ExternalToolFailed;
        }

        var text = toolOutput.ToLowerInvariant();

        if (ContainsAny(text, NoSubtitleMarkers))
        {
            return SubtitleErrorCode.NoSubtitles;
        }

        if (ContainsAny(text, VideoUnavailableMarkers))
        {
            return SubtitleErrorCode.VideoUnavailable;
        }

        return SubtitleErrorCode.ExternalToolFailed;
    }

    private static bool ContainsAny(string text, IReadOnlyList<string> markers)
    {
        foreach (var marker in markers)
        {
            if (text.Contains(marker, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
