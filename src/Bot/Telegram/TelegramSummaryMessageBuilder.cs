namespace Bot.Telegram;

public static class TelegramSummaryMessageBuilder
{
    private const int MaxMessageLength = 3500;
    private const string FirstHeaderTemplate = "*Саммари готово*\nRequestId: `00000000-0000-0000-0000-000000000000`\n\n";
    private const string ContinuationHeaderTemplate = "*Продолжение саммари 999/999*\nRequestId: `00000000-0000-0000-0000-000000000000`\n\n";

    public static IReadOnlyList<TelegramOutgoingMessage> BuildMessages(Guid requestId, string summaryText)
    {
        var normalizedSummary = string.IsNullOrWhiteSpace(summaryText)
            ? "Саммари пустое."
            : summaryText.Trim();
        var escapedSummary = TelegramMarkdown.EscapeMarkdownV2(normalizedSummary);

        var chunks = ChunkText(escapedSummary, MaxMessageLength);
        var messages = new List<TelegramOutgoingMessage>(chunks.Count);

        for (var index = 0; index < chunks.Count; index++)
        {
            var header = BuildHeader(requestId, index, chunks.Count);

            messages.Add(TelegramOutgoingMessage.MarkdownV2(header + chunks[index]));
        }

        return messages;
    }

    private static string BuildHeader(Guid requestId, int index, int totalCount)
    {
        return index == 0
            ? $"*Саммари готово*\nRequestId: `{requestId}`\n\n"
            : $"*Продолжение саммари {index + 1}/{totalCount}*\nRequestId: `{requestId}`\n\n";
    }

    private static List<string> ChunkText(string text, int maxMessageLength)
    {
        var chunks = new List<string>();
        var remaining = text;

        while (remaining.Length > 0)
        {
            var available = chunks.Count == 0
                ? maxMessageLength - FirstHeaderTemplate.Length
                : maxMessageLength - ContinuationHeaderTemplate.Length;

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
            return EnsureValidSplitIndex(text, paragraphBreak);
        }

        var lineBreak = text.LastIndexOf('\n', maxLength);
        if (lineBreak > 0)
        {
            return EnsureValidSplitIndex(text, lineBreak);
        }

        var spaceBreak = text.LastIndexOf(' ', maxLength);
        if (spaceBreak > 0)
        {
            return EnsureValidSplitIndex(text, spaceBreak);
        }

        return EnsureValidSplitIndex(text, maxLength);
    }

    private static int EnsureValidSplitIndex(string text, int splitIndex)
    {
        var adjustedSplitIndex = splitIndex;

        while (adjustedSplitIndex > 0 && EndsWithUnpairedEscape(text, adjustedSplitIndex))
        {
            adjustedSplitIndex--;
        }

        return adjustedSplitIndex == 0 ? splitIndex : adjustedSplitIndex;
    }

    private static bool EndsWithUnpairedEscape(string text, int splitIndex)
    {
        var trailingBackslashCount = 0;

        for (var index = splitIndex - 1; index >= 0 && text[index] == '\\'; index--)
        {
            trailingBackslashCount++;
        }

        return trailingBackslashCount % 2 != 0;
    }
}
