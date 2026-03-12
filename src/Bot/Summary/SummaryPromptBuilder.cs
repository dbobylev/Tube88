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
             Output language: Russian.
             Keep the full summary concise and fact-based. Do not invent facts not present in transcript.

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
