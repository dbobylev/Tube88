namespace Bot.Telegram;

public sealed class TelegramSummaryMessageBuilder : ITelegramSummaryMessageBuilder
{
    private const int MaxMessageLength = 3500;
    private const string EmptySummary = "Саммари пустое.";
    private const string ContinuationHeaderTemplate = "*Продолжение саммари 999/999*\nRequestId: `00000000-0000-0000-0000-000000000000`\n\n";

    private readonly ITelegramMarkdownFormatter _formatter;

    public TelegramSummaryMessageBuilder(ITelegramMarkdownFormatter formatter)
    {
        _formatter = formatter;
    }

    public async Task<IReadOnlyList<TelegramOutgoingMessage>> BuildMessagesAsync(
        Guid requestId,
        string summaryText,
        CancellationToken cancellationToken)
    {
        var normalizedSummary = string.IsNullOrWhiteSpace(summaryText)
            ? EmptySummary
            : summaryText.Trim();
        var maxChunkLength = MaxMessageLength - ContinuationHeaderTemplate.Length;
        var chunks = await _formatter.FormatAsync(normalizedSummary, maxChunkLength, cancellationToken);
        var messages = new List<TelegramOutgoingMessage>(chunks.Count);

        for (var index = 0; index < chunks.Count; index++)
        {
            var header = BuildHeader(requestId, index, chunks.Count);
            var text = header + chunks[index];

            if (text.Length > MaxMessageLength)
            {
                throw new TelegramMarkdownFormattingException(
                    $"Formatted Telegram message exceeded the {MaxMessageLength}-character limit.");
            }

            messages.Add(TelegramOutgoingMessage.MarkdownV2(text));
        }

        return messages;
    }

    private static string BuildHeader(Guid requestId, int index, int totalCount)
    {
        return index == 0
            ? $"*Саммари готово*\nRequestId: `{requestId}`\n\n"
            : $"*Продолжение саммари {index + 1}/{totalCount}*\nRequestId: `{requestId}`\n\n";
    }
}
