namespace Bot.Summary;

public static class SummaryPromptBuilder
{
    public const string PromptVersion = "v3";

    private const string FinalSummaryLengthGuidance =
        "Ориентир для длинного видео — 12–18 тысяч знаков. Если текст выходит длиннее, сначала убери второстепенные примеры и повторяющиеся формулировки.";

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
             Составь фактологичный пересказ по основным темам. Сохрани ключевые тезисы, аргументы, выводы, важные имена и числа.
             Объединяй повторы и оставляй примеры, которые помогают понять аргумент. Не добавляй сведения, которых нет в транскрипте.
             {FinalSummaryLengthGuidance}
             
             Транскрипт:
             {transcript}
             """;
    }

    public static string BuildChunkSummary(string transcript, int chunkNumber, int chunkCount)
    {
        if (string.IsNullOrWhiteSpace(transcript))
        {
            throw new ArgumentException("Transcript text is required.", nameof(transcript));
        }

        if (chunkNumber <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(chunkNumber), "Chunk number must be greater than zero.");
        }

        if (chunkCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(chunkCount), "Chunk count must be greater than zero.");
        }

        if (chunkCount == 1)
        {
            return Build(transcript);
        }

        return BuildFragmentSummary(transcript, $"Это фрагмент {chunkNumber} из {chunkCount}. ");
    }

    internal static string BuildFragmentSummary(string transcript) => BuildFragmentSummary(transcript, "");

    private static string BuildFragmentSummary(string transcript, string position)
    {
        return
            $"""
             Ты делаешь резюме фрагмента длинного видеотранскрипта.
             Всегда отвечай на русском языке, даже если исходный транскрипт на другом языке.
             Пиши только по фактам, не добавляй сведения вне текста и не теряй имена, числа, договоренности и выводы.
             {position}Сделай самодостаточное резюме именно этого фрагмента, чтобы его потом можно было объединить с другими фрагментами.
             
             Фрагмент транскрипта:
             {transcript}
             """;
    }

    public static string BuildMergePrompt(IReadOnlyList<string> partialSummaries, bool isFinalMerge = true)
    {
        if (partialSummaries is null)
        {
            throw new ArgumentNullException(nameof(partialSummaries));
        }

        if (partialSummaries.Count == 0)
        {
            throw new ArgumentException("At least one partial summary is required.", nameof(partialSummaries));
        }

        var mergeInput = BuildMergeInput(partialSummaries);
        var lengthGuidance = isFinalMerge ? $"\n{FinalSummaryLengthGuidance}" : string.Empty;
        return
            $"""
             Ты объединяешь несколько частичных резюме одного длинного видео в одно итоговое резюме.
             Всегда отвечай на русском языке.
             Удали повторы, сохрани ключевые факты, аргументы, выводы, хронологию, причинно-следственные связи, имена, названия и числа.
             Не упоминай, что текст был собран из частей, и не добавляй сведения вне исходных резюме.{lengthGuidance}
             
             Частичные резюме:
             {mergeInput}
             """;
    }

    public static string BuildCondensePrompt(string summary)
    {
        if (string.IsNullOrWhiteSpace(summary))
        {
            throw new ArgumentException("Summary text is required.", nameof(summary));
        }

        return
            $"""
             Сожми резюме ниже, не теряя фактов, имен, чисел и выводов.
             Всегда отвечай на русском языке.
             Удали повторы и второстепенные формулировки, оставь только плотную фактологичную версию текста.
             
             Резюме:
             {summary}
             """;
    }

    public static string BuildMergeInput(IReadOnlyList<string> partialSummaries)
    {
        if (partialSummaries is null)
        {
            throw new ArgumentNullException(nameof(partialSummaries));
        }

        if (partialSummaries.Count == 0)
        {
            throw new ArgumentException("At least one partial summary is required.", nameof(partialSummaries));
        }

        var builder = new System.Text.StringBuilder();
        for (var index = 0; index < partialSummaries.Count; index++)
        {
            var summary = partialSummaries[index];
            if (string.IsNullOrWhiteSpace(summary))
            {
                throw new ArgumentException("Partial summary cannot be blank.", nameof(partialSummaries));
            }

            if (builder.Length > 0)
            {
                builder.AppendLine();
                builder.AppendLine();
            }

            builder.Append("Часть ");
            builder.Append(index + 1);
            builder.AppendLine(":");
            builder.Append(summary.Trim());
        }

        return builder.ToString();
    }
}
