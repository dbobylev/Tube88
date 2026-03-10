namespace Bot.Subtitles;

public static class YtDlpArgumentBuilder
{
    public static IReadOnlyList<string> Build(
        string videoUrl,
        string outputTemplate,
        IReadOnlyList<string>? preferredLanguages)
    {
        if (string.IsNullOrWhiteSpace(videoUrl))
        {
            throw new ArgumentException("Video URL is required.", nameof(videoUrl));
        }

        if (string.IsNullOrWhiteSpace(outputTemplate))
        {
            throw new ArgumentException("Output template is required.", nameof(outputTemplate));
        }

        var languageFilter = BuildLanguageFilter(preferredLanguages);

        // srv1 is an XML subtitle format for YouTube auto captions.
        return
        [
            "--skip-download",
            "--write-auto-subs",
            "--sub-langs", languageFilter,
            "--sub-format", "srv1",
            "--output", outputTemplate,
            videoUrl
        ];
    }

    private static string BuildLanguageFilter(IReadOnlyList<string>? preferredLanguages)
    {
        if (preferredLanguages is null || preferredLanguages.Count == 0)
        {
            return "*";
        }

        var filtered = preferredLanguages
            .Where(static x => !string.IsNullOrWhiteSpace(x))
            .Select(static x => x.Trim())
            .ToArray();

        return filtered.Length == 0 ? "*" : string.Join(',', filtered);
    }
}
