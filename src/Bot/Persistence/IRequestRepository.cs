namespace Bot.Persistence;

public interface IRequestRepository
{
    Task<Guid> CreatePendingRequestAsync(
        long telegramUserId,
        string videoUrl,
        string videoId,
        string traceId,
        CancellationToken cancellationToken);
}
