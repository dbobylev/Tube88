namespace Bot.Telegram;

public interface ITelegramMarkdownFormatter
{
    Task<IReadOnlyList<string>> FormatAsync(
        string markdown,
        int maxUtf16Length,
        CancellationToken cancellationToken);
}
