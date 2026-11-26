namespace Bot.Telegram;

public interface ITelegramNotifier
{
    Task<int> SendMessageAsync(long chatId, TelegramOutgoingMessage message, CancellationToken cancellationToken);
    Task DeleteMessagesBestEffortAsync(long chatId, IReadOnlyList<int> messageIds, CancellationToken cancellationToken);
}
