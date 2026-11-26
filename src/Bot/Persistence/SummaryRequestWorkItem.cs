namespace Bot.Persistence;

public sealed record SummaryRequestWorkItem(
    Guid Id,
    string VideoUrl,
    string VideoId,
    string TraceId,
    long TelegramChatId,
    int RetryCount,
    string PreviousStatus,
    string? VideoTitle = null,
    string? ChannelTitle = null);
