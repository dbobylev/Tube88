namespace Bot.Telegram;

public interface ITelegramSummaryMessageBuilder
{
    IReadOnlyList<TelegramRichSummaryPart> BuildRichMessages(
        string videoTitle, string videoUrl, string? channelTitle, string summaryText);

    Task<IReadOnlyList<TelegramOutgoingMessage>> BuildMessagesAsync(
        string videoTitle,
        string videoUrl,
        string? channelTitle,
        string summaryText,
        CancellationToken cancellationToken);
}
