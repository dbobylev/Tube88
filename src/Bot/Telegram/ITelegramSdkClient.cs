using Telegram.Bot.Types;

namespace Bot.Telegram;

public interface ITelegramSdkClient
{
    Task<IReadOnlyList<Update>> GetUpdatesAsync(long? offset, int timeoutSeconds, CancellationToken cancellationToken);
    Task<int> SendMessageAsync(long chatId, TelegramOutgoingMessage message, CancellationToken cancellationToken);
    Task DeleteMessageAsync(long chatId, int messageId, CancellationToken cancellationToken);
}
