namespace Bot.Telegram;

public interface ITelegramUpdateSource
{
    Task<IReadOnlyList<TelegramInboundMessage>> GetMessagesAsync(
        long? offset,
        int timeoutSeconds,
        CancellationToken cancellationToken);
}
