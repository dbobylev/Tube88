using Telegram.Bot.Types.Enums;

namespace Bot.Telegram;

public sealed record TelegramOutgoingMessage(string Text, ParseMode ParseMode = ParseMode.None)
{
    public static TelegramOutgoingMessage PlainText(string text) => new(text);

    public static TelegramOutgoingMessage MarkdownV2(string text) => new(text, ParseMode.MarkdownV2);
}
