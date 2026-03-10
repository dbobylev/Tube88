namespace Bot.Persistence;

public interface IRequestRepository
{
    Task<Guid> CreatePendingRequestAsync(
        long telegramUserId,
        string videoUrl,
        string videoId,
        string traceId,
        CancellationToken cancellationToken);

    Task<SummaryRequestWorkItem?> TryAcquireNextRequestAsync(CancellationToken cancellationToken);

    Task SaveCompletedResultAsync(
        Guid requestId,
        string traceId,
        SummaryContentData content,
        CancellationToken cancellationToken);

    Task MarkWaitingModelAsync(
        Guid requestId,
        string traceId,
        int retryCount,
        DateTime nextRetryAt,
        string lastModelError,
        CancellationToken cancellationToken);

    Task ScheduleRetryAsync(
        Guid requestId,
        string traceId,
        string errorCode,
        string errorMessage,
        int retryCount,
        DateTime nextRetryAt,
        CancellationToken cancellationToken);

    Task MarkFailedAsync(
        Guid requestId,
        string traceId,
        string errorCode,
        string errorMessage,
        int retryCount,
        string? lastModelError,
        CancellationToken cancellationToken);
}
