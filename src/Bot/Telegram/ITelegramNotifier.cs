namespace Bot.Telegram;

public interface ITelegramNotifier
{
    Task SendMessageAsync(long chatId, string text, CancellationToken cancellationToken);
}
