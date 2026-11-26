namespace Bot.Telegram;

public interface ITelegramSummaryMessageBuilder
{
    TelegramOutgoingMessage? TryBuildRichMessage(string videoTitle, string summaryText);

    Task<IReadOnlyList<TelegramOutgoingMessage>> BuildMessagesAsync(
        string videoTitle,
        string summaryText,
        CancellationToken cancellationToken);
}
