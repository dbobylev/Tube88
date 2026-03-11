namespace Bot.Telegram;

public static class TelegramSummaryMessageBuilder
{
    private const int MaxMessageLength = 3500;

    public static IReadOnlyList<string> BuildMessages(Guid requestId, string summaryText)
    {
        var normalizedSummary = string.IsNullOrWhiteSpace(summaryText)
            ? "Саммари пустое."
            : summaryText.Trim();

        var chunks = ChunkText(normalizedSummary, MaxMessageLength);
        var messages = new List<string>(chunks.Count);

        for (var index = 0; index < chunks.Count; index++)
        {
            var header = index == 0
                ? $"Саммари готово\nRequestId: {requestId}\n\n"
                : $"Продолжение саммари ({index + 1}/{chunks.Count})\nRequestId: {requestId}\n\n";

            messages.Add(header + chunks[index]);
        }

        return messages;
    }

    private static List<string> ChunkText(string text, int maxMessageLength)
    {
        var chunks = new List<string>();
        var remaining = text;

        while (remaining.Length > 0)
        {
            var available = chunks.Count == 0
                ? maxMessageLength - "Саммари готово\nRequestId: 00000000-0000-0000-0000-000000000000\n\n".Length
                : maxMessageLength - "Продолжение саммари (99/99)\nRequestId: 00000000-0000-0000-0000-000000000000\n\n".Length;

            if (remaining.Length <= available)
            {
                chunks.Add(remaining);
                break;
            }

            var splitAt = FindSplitIndex(remaining, available);
            chunks.Add(remaining[..splitAt].TrimEnd());
            remaining = remaining[splitAt..].TrimStart();
        }

        return chunks;
    }

    private static int FindSplitIndex(string text, int maxLength)
    {
        var paragraphBreak = text.LastIndexOf("\n\n", maxLength, StringComparison.Ordinal);
        if (paragraphBreak > 0)
        {
            return paragraphBreak;
        }

        var lineBreak = text.LastIndexOf('\n', maxLength);
        if (lineBreak > 0)
        {
            return lineBreak;
        }

        var spaceBreak = text.LastIndexOf(' ', maxLength);
        if (spaceBreak > 0)
        {
            return spaceBreak;
        }

        return maxLength;
    }
}
