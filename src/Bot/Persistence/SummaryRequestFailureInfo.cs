namespace Bot.Persistence;

public sealed record SummaryRequestFailureInfo(
    long TelegramChatId,
    string Status,
    string? ErrorCode,
    string? ErrorMessage);
