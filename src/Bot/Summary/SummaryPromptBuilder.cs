namespace Bot.Summary;

public static class SummaryPromptBuilder
{
    public const string PromptVersion = "v1";

    public static string Build(string transcript, string? language)
    {
        if (string.IsNullOrWhiteSpace(transcript))
        {
            throw new ArgumentException("Transcript text is required.", nameof(transcript));
        }

        var outputLanguage = ResolveOutputLanguage(language);

        return
            $"""
             You are an assistant that summarizes long video transcripts.
             Output language: {outputLanguage}.
             Keep the summary concise and fact-based. Do not invent facts not present in transcript.

             Return plain text with sections:
             1) Key points (5-10 bullets)
             2) Conclusions (2-4 bullets)

             Transcript:
             {transcript}
             """;
    }

    private static string ResolveOutputLanguage(string? language)
    {
        return (language ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "ru" => "Russian",
            "en" => "English",
            "mixed" => "the dominant language in transcript (Russian or English)",
            _ => "the transcript language"
        };
    }
}
