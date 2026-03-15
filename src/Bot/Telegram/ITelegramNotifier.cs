namespace Bot.Telegram;

public interface ITelegramNotifier
{
    Task SendMessageAsync(long chatId, TelegramOutgoingMessage message, CancellationToken cancellationToken);
}
