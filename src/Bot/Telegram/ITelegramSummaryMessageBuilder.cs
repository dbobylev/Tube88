namespace Bot.Telegram;

public interface ITelegramSummaryMessageBuilder
{
    TelegramOutgoingMessage? TryBuildRichMessage(Guid requestId, string summaryText);

    Task<IReadOnlyList<TelegramOutgoingMessage>> BuildMessagesAsync(
        Guid requestId,
        string summaryText,
        CancellationToken cancellationToken);
}
