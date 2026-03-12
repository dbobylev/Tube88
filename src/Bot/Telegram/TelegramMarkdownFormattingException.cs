namespace Bot.Telegram;

public sealed class TelegramMarkdownFormattingException : Exception
{
    public TelegramMarkdownFormattingException(string message)
        : base(message)
    {
    }

    public TelegramMarkdownFormattingException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
