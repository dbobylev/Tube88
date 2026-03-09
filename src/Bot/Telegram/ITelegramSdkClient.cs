using Telegram.Bot.Types;

namespace Bot.Telegram;

public interface ITelegramSdkClient
{
    Task<IReadOnlyList<Update>> GetUpdatesAsync(long? offset, int timeoutSeconds, CancellationToken cancellationToken);
    Task SendMessageAsync(long chatId, string text, CancellationToken cancellationToken);
}
