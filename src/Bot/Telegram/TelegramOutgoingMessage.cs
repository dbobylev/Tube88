using Telegram.Bot.Types.Enums;

namespace Bot.Telegram;

public sealed record TelegramOutgoingMessage(string Text, ParseMode ParseMode = ParseMode.None)
{
    public bool IsRich { get; private init; }

    public static TelegramOutgoingMessage PlainText(string text) => new(text);

    public static TelegramOutgoingMessage Html(string text) => new(text, ParseMode.Html);

    public static TelegramOutgoingMessage MarkdownV2(string text) => new(text, ParseMode.MarkdownV2);

    public static TelegramOutgoingMessage RichMarkdown(string markdown) => new(markdown) { IsRich = true };
}
