namespace Bot.Persistence;

public sealed record SummaryRequestWorkItem(
    Guid Id,
    string VideoUrl,
    string VideoId,
    string TraceId,
    int RetryCount,
    string PreviousStatus);
