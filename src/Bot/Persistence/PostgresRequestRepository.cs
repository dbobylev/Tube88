using System.Text.Json;

namespace Bot.Persistence;

public sealed class PostgresRequestRepository : IRequestRepository
{
    private const string InsertRequestSql = """
        INSERT INTO summary_requests (
            id,
            telegram_user_id,
            video_url,
            video_id,
            status,
            trace_id,
            retry_count,
            next_retry_at,
            last_model_error,
            created_at,
            updated_at
        ) VALUES (
            @id,
            @telegram_user_id,
            @video_url,
            @video_id,
            @status,
            @trace_id,
            @retry_count,
            @next_retry_at,
            @last_model_error,
            @created_at,
            @updated_at
        );
        """;

    private const string InsertEventSql = """
        INSERT INTO request_events (
            id,
            request_id,
            event_type,
            payload_json,
            trace_id,
            created_at
        ) VALUES (
            @id,
            @request_id,
            @event_type,
            @payload_json::jsonb,
            @trace_id,
            @created_at
        );
        """;

    private readonly ISqlExecutor _sqlExecutor;
    private readonly ISystemClock _clock;

    public PostgresRequestRepository(ISqlExecutor sqlExecutor, ISystemClock clock)
    {
        _sqlExecutor = sqlExecutor;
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

        var requestStatement = new SqlStatement(
            InsertRequestSql,
            new Dictionary<string, object?>
            {
                ["id"] = requestId,
                ["telegram_user_id"] = telegramUserId.ToString(),
                ["video_url"] = videoUrl,
                ["video_id"] = videoId,
                ["status"] = "Pending",
                ["trace_id"] = traceId,
                ["retry_count"] = 0,
                ["next_retry_at"] = DBNull.Value,
                ["last_model_error"] = DBNull.Value,
                ["created_at"] = now,
                ["updated_at"] = now
            });

        var requestCreatedEvent = BuildEventStatement(
            requestId,
            "RequestCreated",
            JsonSerializer.Serialize(new { videoId, source = "telegram" }),
            traceId,
            now);

        var workerQueuedEvent = BuildEventStatement(
            requestId,
            "WorkerQueued",
            JsonSerializer.Serialize(new { reason = "new_request" }),
            traceId,
            now);

        await _sqlExecutor.ExecuteInTransactionAsync(async session =>
        {
            await session.ExecuteAsync(requestStatement, cancellationToken);
            await session.ExecuteAsync(requestCreatedEvent, cancellationToken);
            await session.ExecuteAsync(workerQueuedEvent, cancellationToken);
        }, cancellationToken);

        return requestId;
    }

    private static SqlStatement BuildEventStatement(Guid requestId, string eventType, string payloadJson, string traceId, DateTime createdAt)
    {
        return new SqlStatement(
            InsertEventSql,
            new Dictionary<string, object?>
            {
                ["id"] = Guid.NewGuid(),
                ["request_id"] = requestId,
                ["event_type"] = eventType,
                ["payload_json"] = payloadJson,
                ["trace_id"] = traceId,
                ["created_at"] = createdAt
            });
    }
}
