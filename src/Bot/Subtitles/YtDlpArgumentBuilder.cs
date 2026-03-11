namespace Bot.Subtitles;

public static class YtDlpArgumentBuilder
{
    private const string AnyLanguage = "all";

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
            "--js-runtimes", "node",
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
            return AnyLanguage;
        }

        var filtered = preferredLanguages
            .Where(static x => !string.IsNullOrWhiteSpace(x))
            .Select(static x => NormalizeLanguageSelector(x.Trim()))
            .ToArray();

        if (filtered.Length == 0)
        {
            return AnyLanguage;
        }

        if (filtered.Any(static x => x.Equals(AnyLanguage, StringComparison.OrdinalIgnoreCase)))
        {
            return AnyLanguage;
        }

        return string.Join(',', filtered);
    }

    private static string NormalizeLanguageSelector(string language)
    {
        return language == "*" ? AnyLanguage : language;
    }
}
