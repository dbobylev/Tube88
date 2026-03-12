namespace Bot.Telegram;

public interface ITelegramSummaryMessageBuilder
{
    Task<IReadOnlyList<TelegramOutgoingMessage>> BuildMessagesAsync(
        Guid requestId,
        string summaryText,
        CancellationToken cancellationToken);
}
