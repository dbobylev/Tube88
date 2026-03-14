namespace Bot.Persistence;

public sealed record PendingRequestRegistration(
    Guid RequestId,
    int QueuePosition,
    int EstimatedWaitMinutes,
    bool IsModelUnavailable);
