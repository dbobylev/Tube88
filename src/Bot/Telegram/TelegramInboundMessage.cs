namespace Bot.Telegram;

public sealed record TelegramInboundMessage(
    long UpdateId, long ChatId, long? FromUserId, string? Text, int? PrivateChatMessageId = null);
