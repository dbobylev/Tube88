namespace Bot.Subtitles;

public static class YtDlpArgumentBuilder
{
    public static IReadOnlyList<string> BuildListSubtitles(string videoUrl)
    {
        if (string.IsNullOrWhiteSpace(videoUrl))
        {
            throw new ArgumentException("Video URL is required.", nameof(videoUrl));
        }

        return
        [
            "--list-subs",
            "--js-runtimes", "node",
            videoUrl
        ];
    }

    public static IReadOnlyList<string> BuildDownload(
        string videoUrl,
        string outputTemplate,
        string subtitleSelector)
    {
        if (string.IsNullOrWhiteSpace(videoUrl))
        {
            throw new ArgumentException("Video URL is required.", nameof(videoUrl));
        }

        if (string.IsNullOrWhiteSpace(outputTemplate))
        {
            throw new ArgumentException("Output template is required.", nameof(outputTemplate));
        }

        if (string.IsNullOrWhiteSpace(subtitleSelector))
        {
            throw new ArgumentException("Subtitle selector is required.", nameof(subtitleSelector));
        }

        // srv1 is an XML subtitle format for YouTube auto captions.
        return
        [
            "--skip-download",
            "--write-auto-subs",
            "--js-runtimes", "node",
            "--sub-langs", subtitleSelector,
            "--sub-format", "srv1",
            "--output", outputTemplate,
            videoUrl
        ];
    }
}
