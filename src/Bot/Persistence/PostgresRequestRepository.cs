using System.Text.Json;
using Bot.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Bot.Persistence;

public sealed class PostgresRequestRepository : IRequestRepository
{
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ISystemClock _clock;

    public PostgresRequestRepository(IDbContextFactory<AppDbContext> dbContextFactory, ISystemClock clock)
    {
        _dbContextFactory = dbContextFactory;
        _clock = clock;
    }

    public async Task<Guid> CreatePendingRequestAsync(
        long telegramUserId,
        string videoUrl,
        string videoId,
        string traceId,
        CancellationToken cancellationToken)
    {
        var requestId = Guid.NewGuid();
        var now = _clock.UtcNow;

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var request = new SummaryRequestEntity
        {
            Id = requestId,
            TelegramUserId = telegramUserId.ToString(),
            VideoUrl = videoUrl,
            VideoId = videoId,
            Status = "Pending",
            TraceId = traceId,
            RetryCount = 0,
            NextRetryAt = null,
            LastModelError = null,
            CreatedAt = now,
            UpdatedAt = now
        };

        var requestCreatedEvent = BuildEventEntity(
            requestId,
            "RequestCreated",
            JsonSerializer.Serialize(new { videoId, source = "telegram" }),
            traceId,
            now);

        var workerQueuedEvent = BuildEventEntity(
            requestId,
            "WorkerQueued",
            JsonSerializer.Serialize(new { reason = "new_request" }),
            traceId,
            now);

        dbContext.SummaryRequests.Add(request);
        dbContext.RequestEvents.Add(requestCreatedEvent);
        dbContext.RequestEvents.Add(workerQueuedEvent);

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return requestId;
    }

    private static RequestEventEntity BuildEventEntity(
        Guid requestId,
        string eventType,
        string payloadJson,
        string traceId,
        DateTime createdAt)
    {
        return new RequestEventEntity
        {
            Id = Guid.NewGuid(),
            RequestId = requestId,
            EventType = eventType,
            PayloadJson = payloadJson,
            TraceId = traceId,
            CreatedAt = createdAt
        };
    }
}
