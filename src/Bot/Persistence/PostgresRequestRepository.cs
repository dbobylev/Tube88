using System.Text.Json;
using Bot.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Bot.Persistence;

public sealed class PostgresRequestRepository : IRequestRepository
{
    private const int EstimatedWaitPerRequestMinutes = 10;
    private const string PendingStatus = "Pending";
    private const string ProcessingStatus = "Processing";
    private const string WaitingModelStatus = "WaitingModel";
    private const string CompletedStatus = "Completed";
    private const string FailedStatus = "Failed";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ISystemClock _clock;

    public PostgresRequestRepository(IDbContextFactory<AppDbContext> dbContextFactory, ISystemClock clock)
    {
        _dbContextFactory = dbContextFactory;
        _clock = clock;
    }

    public async Task<PendingRequestRegistration> CreatePendingRequestAsync(
        long telegramUserId,
        long telegramChatId,
        string videoUrl,
        string videoId,
        string traceId,
        CancellationToken cancellationToken,
        string? videoTitle = null,
        string? channelTitle = null,
        int? telegramSourceMessageId = null)
    {
        var requestId = Guid.NewGuid();
        var now = _clock.UtcNow;

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var activeRequestCount = await dbContext.SummaryRequests.CountAsync(
            x => x.Status == PendingStatus
                || x.Status == ProcessingStatus
                || x.Status == WaitingModelStatus,
            cancellationToken);
        var queuePosition = activeRequestCount + 1;
        var estimatedWaitMinutes = queuePosition * EstimatedWaitPerRequestMinutes;
        var isModelUnavailable = await dbContext.SummaryRequests.AnyAsync(
            x => x.Status == WaitingModelStatus,
            cancellationToken);

        var request = new SummaryRequestEntity
        {
            Id = requestId,
            TelegramUserId = telegramUserId.ToString(),
            TelegramChatId = telegramChatId,
            TelegramSourceMessageId = telegramSourceMessageId,
            VideoUrl = videoUrl,
            VideoId = videoId,
            VideoTitle = videoTitle,
            ChannelTitle = channelTitle,
            Status = PendingStatus,
            TraceId = traceId,
            RetryCount = 0,
            NextRetryAt = null,
            LastModelError = null,
            CreatedAt = now,
            UpdatedAt = now
        };

        dbContext.SummaryRequests.Add(request);
        dbContext.RequestEvents.Add(BuildEventEntity(
            requestId,
            "RequestCreated",
            SerializePayload(new
            {
                videoId,
                source = "telegram",
                telegramChatId,
                queuePosition,
                estimatedWaitMinutes,
                isModelUnavailable
            }),
            traceId,
            now));
        dbContext.RequestEvents.Add(BuildEventEntity(
            requestId,
            "WorkerQueued",
            SerializePayload(new { reason = "new_request" }),
            traceId,
            now));

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new PendingRequestRegistration(
            requestId,
            queuePosition,
            estimatedWaitMinutes,
            isModelUnavailable);
    }

    public async Task<bool> SaveAcknowledgementAndCheckCompletionAsync(
        Guid requestId, int messageId, CancellationToken cancellationToken)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var updated = await dbContext.SummaryRequests
            .Where(request => request.Id == requestId && request.Status != CompletedStatus)
            .ExecuteUpdateAsync(update => update.SetProperty(request => request.TelegramAckMessageId, messageId),
                cancellationToken);
        return updated == 0 && await dbContext.SummaryRequests
            .AnyAsync(request => request.Id == requestId && request.Status == CompletedStatus, cancellationToken);
    }

    public async Task<SummaryRequestWorkItem?> TryAcquireNextRequestAsync(CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        AcquiredRequestRow? acquired;
        if (dbContext.Database.IsNpgsql())
        {
            acquired = await AcquireWithSkipLockedAsync(dbContext, now, cancellationToken);
        }
        else
        {
            acquired = await AcquireWithCompareExchangeAsync(dbContext, now, cancellationToken);
        }

        if (acquired is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        if (string.Equals(acquired.PreviousStatus, WaitingModelStatus, StringComparison.Ordinal))
        {
            dbContext.RequestEvents.Add(BuildEventEntity(
                acquired.Id,
                "ModelAvailable",
                SerializePayload(new { previousStatus = acquired.PreviousStatus }),
                acquired.TraceId,
                now));
        }

        dbContext.RequestEvents.Add(BuildEventEntity(
            acquired.Id,
            "WorkerPicked",
            SerializePayload(new { previousStatus = acquired.PreviousStatus }),
            acquired.TraceId,
            now));

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new SummaryRequestWorkItem(
            acquired.Id,
            acquired.VideoUrl,
            acquired.VideoId,
            acquired.TraceId,
            acquired.TelegramChatId,
            acquired.RetryCount,
            acquired.PreviousStatus,
            acquired.VideoTitle,
            acquired.ChannelTitle);
    }

    public async Task SaveGeneratedSummaryAsync(
        Guid requestId,
        string traceId,
        SummaryContentData content,
        CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var request = await dbContext.SummaryRequests.SingleAsync(x => x.Id == requestId, cancellationToken);
        var existingContent = await dbContext.SummaryContents.SingleOrDefaultAsync(x => x.RequestId == requestId, cancellationToken);

        if (existingContent is null)
        {
            dbContext.SummaryContents.Add(new SummaryContentEntity
            {
                Id = Guid.NewGuid(),
                RequestId = requestId,
                SubtitleText = content.SubtitleText,
                SummaryText = content.SummaryText,
                Language = content.Language,
                SubtitleSource = content.SubtitleSource,
                CreatedAt = now,
                UpdatedAt = now
            });
        }
        else
        {
            existingContent.SubtitleText = content.SubtitleText;
            existingContent.SummaryText = content.SummaryText;
            existingContent.Language = content.Language;
            existingContent.SubtitleSource = content.SubtitleSource;
            existingContent.UpdatedAt = now;
        }

        request.UpdatedAt = now;

        dbContext.RequestEvents.Add(BuildEventEntity(
            requestId,
            "SubtitlesFetched",
            SerializePayload(new
            {
                content.Language,
                content.SubtitleSource,
                subtitleLength = content.SubtitleText.Length
            }),
            traceId,
            now));
        dbContext.RequestEvents.Add(BuildEventEntity(
            requestId,
            "SummaryGenerated",
            SerializePayload(new { summaryLength = content.SummaryText.Length }),
            traceId,
            now));

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<SummaryContentData?> GetSummaryContentAsync(Guid requestId, CancellationToken cancellationToken)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await dbContext.SummaryContents
            .AsNoTracking()
            .Where(x => x.RequestId == requestId)
            .Select(x => new SummaryContentData(
                x.SubtitleText,
                x.SummaryText,
                x.Language,
                x.SubtitleSource))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<SummaryRequestFailureInfo?> GetFailureInfoAsync(Guid requestId, CancellationToken cancellationToken)
    {
        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await dbContext.SummaryRequests
            .AsNoTracking()
            .Where(x => x.Id == requestId)
            .Select(x => new SummaryRequestFailureInfo(
                x.TelegramChatId,
                x.Status,
                x.ErrorCode,
                x.ErrorMessage))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<int[]> MarkCompletedAsync(
        Guid requestId,
        string traceId,
        int deliveredMessageCount,
        CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var request = await dbContext.SummaryRequests.SingleAsync(x => x.Id == requestId, cancellationToken);
        request.Status = CompletedStatus;
        request.ErrorCode = null;
        request.ErrorMessage = null;
        request.NextRetryAt = null;
        request.LastModelError = null;
        request.RetryCount = 0;
        request.UpdatedAt = now;

        dbContext.RequestEvents.Add(BuildEventEntity(
            requestId,
            "DeliverySucceeded",
            SerializePayload(new { deliveredMessageCount }),
            traceId,
            now));

        await dbContext.SaveChangesAsync(cancellationToken);

        int[] messageIds = [];
        if (request.TelegramSourceMessageId is int sourceMessageId)
        {
            // The completed row is locked until commit. Read any confirmation saved before that update.
            var ackMessageId = await dbContext.SummaryRequests
                .Where(x => x.Id == requestId)
                .Select(x => x.TelegramAckMessageId)
                .SingleAsync(cancellationToken);
            messageIds = ackMessageId is int ack ? [sourceMessageId, ack] : [sourceMessageId];
        }

        await transaction.CommitAsync(cancellationToken);
        return messageIds;
    }

    public async Task MarkWaitingModelAsync(
        Guid requestId,
        string traceId,
        int retryCount,
        DateTime nextRetryAt,
        string lastModelError,
        CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var request = await dbContext.SummaryRequests.SingleAsync(x => x.Id == requestId, cancellationToken);
        request.Status = WaitingModelStatus;
        request.ErrorCode = null;
        request.ErrorMessage = null;
        request.RetryCount = retryCount;
        request.NextRetryAt = nextRetryAt;
        request.LastModelError = lastModelError;
        request.UpdatedAt = now;

        dbContext.RequestEvents.Add(BuildEventEntity(
            requestId,
            "ModelUnavailable",
            SerializePayload(new { retryCount, nextRetryAt, lastModelError }),
            traceId,
            now));
        dbContext.RequestEvents.Add(BuildEventEntity(
            requestId,
            "RetryScheduled",
            SerializePayload(new { retryCount, nextRetryAt, reason = "model_unavailable" }),
            traceId,
            now));

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task ScheduleRetryAsync(
        Guid requestId,
        string traceId,
        string errorCode,
        string errorMessage,
        int retryCount,
        DateTime nextRetryAt,
        CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var request = await dbContext.SummaryRequests.SingleAsync(x => x.Id == requestId, cancellationToken);
        request.Status = PendingStatus;
        request.ErrorCode = errorCode;
        request.ErrorMessage = errorMessage;
        request.RetryCount = retryCount;
        request.NextRetryAt = nextRetryAt;
        request.LastModelError = null;
        request.UpdatedAt = now;

        dbContext.RequestEvents.Add(BuildEventEntity(
            requestId,
            "RetryScheduled",
            SerializePayload(new { errorCode, retryCount, nextRetryAt }),
            traceId,
            now));

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task MarkFailedAsync(
        Guid requestId,
        string traceId,
        string errorCode,
        string errorMessage,
        int retryCount,
        string? lastModelError,
        CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;

        await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var request = await dbContext.SummaryRequests.SingleAsync(x => x.Id == requestId, cancellationToken);
        request.Status = FailedStatus;
        request.ErrorCode = errorCode;
        request.ErrorMessage = errorMessage;
        request.RetryCount = retryCount;
        request.NextRetryAt = null;
        request.LastModelError = lastModelError;
        request.UpdatedAt = now;

        dbContext.RequestEvents.Add(BuildEventEntity(
            requestId,
            "NonRecoverableError",
            SerializePayload(new { errorCode, errorMessage }),
            traceId,
            now));

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<AcquiredRequestRow?> AcquireWithSkipLockedAsync(
        AppDbContext dbContext,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var nowParameter = new NpgsqlParameter("now", NpgsqlTypes.NpgsqlDbType.TimestampTz)
        {
            Value = now
        };

        const string sql =
            """
            WITH candidate AS (
                SELECT id, status
                FROM summary_requests
                WHERE status IN ('Pending', 'WaitingModel')
                  AND (next_retry_at IS NULL OR next_retry_at <= @now)
                ORDER BY CASE status WHEN 'Pending' THEN 0 ELSE 1 END, created_at
                LIMIT 1
                FOR UPDATE SKIP LOCKED
            )
            UPDATE summary_requests AS request
            SET status = 'Processing',
                error_code = NULL,
                error_message = NULL,
                next_retry_at = NULL,
                last_model_error = NULL,
                updated_at = @now
            FROM candidate
            WHERE request.id = candidate.id
            RETURNING request.id,
                      request.telegram_chat_id,
                      request.video_url,
                      request.video_id,
                      request.video_title,
                      request.channel_title,
                      request.trace_id,
                      request.retry_count,
                      candidate.status AS previous_status;
            """;

        try
        {
            var connection = dbContext.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open)
            {
                await connection.OpenAsync(cancellationToken);
            }

            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.Transaction = dbContext.Database.CurrentTransaction?.GetDbTransaction();
            command.Parameters.Add(nowParameter);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return null;
            }

            return new AcquiredRequestRow
            {
                Id = reader.GetFieldValue<Guid>(reader.GetOrdinal("id")),
                TelegramChatId = reader.GetInt64(reader.GetOrdinal("telegram_chat_id")),
                VideoUrl = reader.GetString(reader.GetOrdinal("video_url")),
                VideoId = reader.GetString(reader.GetOrdinal("video_id")),
                VideoTitle = ReadOptionalString("video_title"),
                ChannelTitle = ReadOptionalString("channel_title"),
                TraceId = reader.GetString(reader.GetOrdinal("trace_id")),
                RetryCount = reader.GetInt32(reader.GetOrdinal("retry_count")),
                PreviousStatus = reader.GetString(reader.GetOrdinal("previous_status"))
            };

            string? ReadOptionalString(string columnName)
            {
                var ordinal = reader.GetOrdinal(columnName);
                return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
            }
        }
        catch (PostgresException ex)
        {
            throw new InvalidOperationException(
                $"""
                AcquireWithSkipLockedAsync failed.

                SqlState: {ex.SqlState}
                Message: {ex.MessageText}
                Position: {ex.Position}
                Detail: {ex.Detail}
                Hint: {ex.Hint}
                Where: {ex.Where}
                InternalQuery: {ex.InternalQuery}

                Parameter now: {now:o}
                Parameter now.Kind: {now.Kind}
                Parameter DbType: {nowParameter.DbType}
                Parameter NpgsqlDbType: {nowParameter.NpgsqlDbType}

                SQL:
                {sql}
                """,
                ex);
        }
    }

    private async Task<AcquiredRequestRow?> AcquireWithCompareExchangeAsync(
        AppDbContext dbContext,
        DateTime now,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var candidate = await dbContext.SummaryRequests
                .AsNoTracking()
                .Where(x =>
                    (x.Status == PendingStatus || x.Status == WaitingModelStatus)
                    && (x.NextRetryAt == null || x.NextRetryAt <= now))
                .OrderBy(x => x.Status == PendingStatus ? 0 : 1)
                .ThenBy(x => x.CreatedAt)
                .Select(x => new AcquiredRequestRow
                {
                    Id = x.Id,
                    TelegramChatId = x.TelegramChatId,
                    VideoUrl = x.VideoUrl,
                    VideoId = x.VideoId,
                    VideoTitle = x.VideoTitle,
                    ChannelTitle = x.ChannelTitle,
                    TraceId = x.TraceId,
                    RetryCount = x.RetryCount,
                    PreviousStatus = x.Status
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (candidate is null)
            {
                return null;
            }

            var updated = await dbContext.SummaryRequests
                .Where(x => x.Id == candidate.Id && x.Status == candidate.PreviousStatus)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.Status, ProcessingStatus)
                    .SetProperty(x => x.ErrorCode, (string?)null)
                    .SetProperty(x => x.ErrorMessage, (string?)null)
                    .SetProperty(x => x.NextRetryAt, (DateTime?)null)
                    .SetProperty(x => x.LastModelError, (string?)null)
                    .SetProperty(x => x.UpdatedAt, now), cancellationToken);

            if (updated == 1)
            {
                return candidate;
            }

            dbContext.ChangeTracker.Clear();
        }

        return null;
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

    private static string SerializePayload(object payload)
    {
        return JsonSerializer.Serialize(payload, JsonOptions);
    }

    private sealed class AcquiredRequestRow
    {
        public Guid Id { get; init; }
        public long TelegramChatId { get; init; }
        public string VideoUrl { get; init; } = string.Empty;
        public string VideoId { get; init; } = string.Empty;
        public string? VideoTitle { get; init; }
        public string? ChannelTitle { get; init; }
        public string TraceId { get; init; } = string.Empty;
        public int RetryCount { get; init; }
        public string PreviousStatus { get; init; } = string.Empty;
    }
}
