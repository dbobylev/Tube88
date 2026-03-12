namespace Bot.Summary;

public static class SummaryPromptBuilder
{
    public const string PromptVersion = "v2";

    public static string Build(string transcript)
    {
        if (string.IsNullOrWhiteSpace(transcript))
        {
            throw new ArgumentException("Transcript text is required.", nameof(transcript));
        }

        return
            $"""
             Ты делаешь резюме длинных видеотранскриптов.
             Всегда отвечай на русском языке, даже если исходный транскрипт на другом языке.
             Пиши подробно, по фактам и не добавляй сведения, которых нет в транскрипте.
             Пользователь должен полностью понять основной смысл интервью или разговора.
             
             Транскрипт:
             {transcript}
             """;
    }
}
