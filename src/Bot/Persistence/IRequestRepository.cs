namespace Bot.Persistence;

public interface IRequestRepository
{
    Task<PendingRequestRegistration> CreatePendingRequestAsync(
        long telegramUserId,
        long telegramChatId,
        string videoUrl,
        string videoId,
        string traceId,
        CancellationToken cancellationToken,
        string? videoTitle = null,
        string? channelTitle = null,
        int? telegramSourceMessageId = null);

    Task<bool> SaveAcknowledgementAndCheckCompletionAsync(
        Guid requestId, int messageId, CancellationToken cancellationToken);

    Task<SummaryRequestWorkItem?> TryAcquireNextRequestAsync(CancellationToken cancellationToken);

    Task SaveGeneratedSummaryAsync(
        Guid requestId,
        string traceId,
        SummaryContentData content,
        CancellationToken cancellationToken);

    Task<SummaryContentData?> GetSummaryContentAsync(Guid requestId, CancellationToken cancellationToken);

    Task<SummaryRequestFailureInfo?> GetFailureInfoAsync(Guid requestId, CancellationToken cancellationToken);

    Task<int[]> MarkCompletedAsync(
        Guid requestId,
        string traceId,
        int deliveredMessageCount,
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
