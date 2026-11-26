using Bot.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Bot.Tests;

public sealed class PostgresRequestRepositoryTests
{
    [Fact]
    public void VideoMetadataMigration_AddsNullableColumnsToExistingPostgresSchema()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=migration_test")
            .Options;
        using var context = new AppDbContext(options);
        var upgradeSql = context.GetService<IMigrator>().GenerateScript(
            "20260314143653_AddLastRequestLogView", "20261126000000_AddVideoMetadata");

        Assert.Contains("ALTER TABLE summary_requests ADD channel_title text;", upgradeSql, StringComparison.Ordinal);
        Assert.Contains("ALTER TABLE summary_requests ADD video_title text;", upgradeSql, StringComparison.Ordinal);
    }

    [Fact]
    public void TelegramMessageIdsMigration_AddsNullableColumnsToExistingPostgresSchema()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=migration_test")
            .Options;
        using var context = new AppDbContext(options);
        var upgradeSql = context.GetService<IMigrator>().GenerateScript(
            "20261126000000_AddVideoMetadata", "20261126010000_AddTelegramRequestMessageIds");

        Assert.Contains("ALTER TABLE summary_requests ADD telegram_source_message_id integer;", upgradeSql, StringComparison.Ordinal);
        Assert.Contains("ALTER TABLE summary_requests ADD telegram_ack_message_id integer;", upgradeSql, StringComparison.Ordinal);
        Assert.False(context.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task MarkCompletedAsync_LeavesLateAcknowledgementForTheCallerToDelete()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await EnsureCreatedAsync(options);
        var repository = new PostgresRequestRepository(new TestDbContextFactory(options),
            new FakeClock(new DateTime(2026, 11, 26, 1, 0, 0, DateTimeKind.Utc)));
        var request = await repository.CreatePendingRequestAsync(1001, 2001, "https://youtu.be/dQw4w9WgXcQ",
            "dQw4w9WgXcQ", "trace", CancellationToken.None, telegramSourceMessageId: 23);

        var messageIds = await repository.MarkCompletedAsync(request.RequestId, "trace", 1, CancellationToken.None);
        var completed = await repository.SaveAcknowledgementAndCheckCompletionAsync(request.RequestId, 25, CancellationToken.None);

        Assert.Equal([23], messageIds);
        Assert.True(completed);
    }

    [Fact]
    public async Task CreatePendingRequestAsync_CreatesRequestAndExpectedEvents()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await EnsureCreatedAsync(options);

        var fixedNow = new DateTime(2026, 3, 9, 12, 0, 0, DateTimeKind.Utc);
        var repository = new PostgresRequestRepository(new TestDbContextFactory(options), new FakeClock(fixedNow));

        var registration = await repository.CreatePendingRequestAsync(
            telegramUserId: 1001,
            telegramChatId: 2001,
            videoUrl: "https://youtu.be/dQw4w9WgXcQ",
            videoId: "dQw4w9WgXcQ",
            traceId: "trace-123",
            cancellationToken: CancellationToken.None);
        var requestId = registration.RequestId;

        await using var verifyContext = new AppDbContext(options);
        var request = await verifyContext.SummaryRequests.SingleAsync(x => x.Id == requestId);
        var events = await verifyContext.RequestEvents
            .Where(x => x.RequestId == requestId)
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.EventType)
            .ToListAsync();

        Assert.Equal("Pending", request.Status);
        Assert.Equal("trace-123", request.TraceId);
        Assert.Equal("dQw4w9WgXcQ", request.VideoId);
        Assert.Equal(2001, request.TelegramChatId);
        Assert.Equal(1, registration.QueuePosition);
        Assert.Equal(10, registration.EstimatedWaitMinutes);
        Assert.False(registration.IsModelUnavailable);
        Assert.Equal(2, events.Count);
        Assert.Contains(events, x => x.EventType == "RequestCreated");
        Assert.Contains(events, x => x.EventType == "WorkerQueued");
    }

    [Fact]
    public async Task TryAcquireNextRequestAsync_TransitionsRequestToProcessing_AndWritesWorkerEvent()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await EnsureCreatedAsync(options);

        var fixedNow = new DateTime(2026, 3, 10, 8, 0, 0, DateTimeKind.Utc);
        var repository = new PostgresRequestRepository(new TestDbContextFactory(options), new FakeClock(fixedNow));
        var requestId = (await repository.CreatePendingRequestAsync(
            telegramUserId: 1001,
            telegramChatId: 2001,
            videoUrl: "https://youtu.be/dQw4w9WgXcQ",
            videoId: "dQw4w9WgXcQ",
            traceId: "trace-123",
            cancellationToken: CancellationToken.None,
            videoTitle: "Название\nролика",
            channelTitle: "Название канала")).RequestId;

        var workItem = await repository.TryAcquireNextRequestAsync(CancellationToken.None);

        Assert.NotNull(workItem);
        Assert.Equal(requestId, workItem!.Id);
        Assert.Equal("Pending", workItem.PreviousStatus);
        Assert.Equal(2001, workItem.TelegramChatId);
        Assert.Equal("Название\nролика", workItem.VideoTitle);
        Assert.Equal("Название канала", workItem.ChannelTitle);

        await using var verifyContext = new AppDbContext(options);
        var request = await verifyContext.SummaryRequests.SingleAsync(x => x.Id == requestId);
        var workerPickedEvents = await verifyContext.RequestEvents
            .Where(x => x.RequestId == requestId && x.EventType == "WorkerPicked")
            .ToListAsync();

        Assert.Equal("Processing", request.Status);
        Assert.Single(workerPickedEvents);
    }

    [Fact]
    public async Task TryAcquireNextRequestAsync_DoesNotReturnSameRequestTwice_WhenWorkersRace()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.db");

        try
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite($"Data Source={databasePath};Pooling=False")
                .Options;

            await EnsureCreatedAsync(options);

            var fixedNow = new DateTime(2026, 3, 10, 9, 0, 0, DateTimeKind.Utc);
            var factory = new TestDbContextFactory(options);
            var creator = new PostgresRequestRepository(factory, new FakeClock(fixedNow));

            var requestId = (await creator.CreatePendingRequestAsync(
                telegramUserId: 1001,
                telegramChatId: 2001,
                videoUrl: "https://youtu.be/dQw4w9WgXcQ",
                videoId: "dQw4w9WgXcQ",
                traceId: "trace-123",
                cancellationToken: CancellationToken.None)).RequestId;

            var repository1 = new PostgresRequestRepository(factory, new FakeClock(fixedNow));
            var repository2 = new PostgresRequestRepository(factory, new FakeClock(fixedNow));

            var acquiredResults = await Task.WhenAll(
                repository1.TryAcquireNextRequestAsync(CancellationToken.None),
                repository2.TryAcquireNextRequestAsync(CancellationToken.None));

            var acquired = acquiredResults
                .Where(x => x is not null)
                .Cast<SummaryRequestWorkItem>()
                .ToList();

            Assert.Single(acquired);
            Assert.Equal(requestId, acquired[0].Id);

            await using var verifyContext = new AppDbContext(options);
            var workerPickedEvents = await verifyContext.RequestEvents
                .Where(x => x.RequestId == requestId && x.EventType == "WorkerPicked")
                .ToListAsync();

            Assert.Single(workerPickedEvents);
        }
        finally
        {
            if (File.Exists(databasePath))
            {
                File.Delete(databasePath);
            }
        }
    }

    [Fact]
    public async Task CreatePendingRequestAsync_ReturnsQueuePosition_ForActiveRequests()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await EnsureCreatedAsync(options);

        var fixedNow = new DateTime(2026, 3, 10, 10, 0, 0, DateTimeKind.Utc);
        var repository = new PostgresRequestRepository(new TestDbContextFactory(options), new FakeClock(fixedNow));

        await repository.CreatePendingRequestAsync(
            telegramUserId: 1001,
            telegramChatId: 2001,
            videoUrl: "https://youtu.be/first",
            videoId: "first",
            traceId: "trace-first",
            cancellationToken: CancellationToken.None);
        await repository.TryAcquireNextRequestAsync(CancellationToken.None);

        await repository.CreatePendingRequestAsync(
            telegramUserId: 1002,
            telegramChatId: 2002,
            videoUrl: "https://youtu.be/second",
            videoId: "second",
            traceId: "trace-second",
            cancellationToken: CancellationToken.None);

        var registration = await repository.CreatePendingRequestAsync(
            telegramUserId: 1003,
            telegramChatId: 2003,
            videoUrl: "https://youtu.be/third",
            videoId: "third",
            traceId: "trace-third",
            cancellationToken: CancellationToken.None);

        Assert.Equal(3, registration.QueuePosition);
        Assert.Equal(30, registration.EstimatedWaitMinutes);
        Assert.False(registration.IsModelUnavailable);
    }

    [Fact]
    public async Task CreatePendingRequestAsync_ReturnsModelUnavailable_WhenWaitingModelExists()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await EnsureCreatedAsync(options);

        var fixedNow = new DateTime(2026, 3, 10, 11, 0, 0, DateTimeKind.Utc);
        var repository = new PostgresRequestRepository(new TestDbContextFactory(options), new FakeClock(fixedNow));

        var waitingRequestId = (await repository.CreatePendingRequestAsync(
            telegramUserId: 1001,
            telegramChatId: 2001,
            videoUrl: "https://youtu.be/waiting",
            videoId: "waiting",
            traceId: "trace-waiting",
            cancellationToken: CancellationToken.None)).RequestId;

        await repository.MarkWaitingModelAsync(
            waitingRequestId,
            traceId: "trace-waiting",
            retryCount: 1,
            nextRetryAt: fixedNow.AddMinutes(1),
            lastModelError: "model unavailable",
            cancellationToken: CancellationToken.None);

        var registration = await repository.CreatePendingRequestAsync(
            telegramUserId: 1002,
            telegramChatId: 2002,
            videoUrl: "https://youtu.be/new",
            videoId: "new",
            traceId: "trace-new",
            cancellationToken: CancellationToken.None);

        Assert.Equal(2, registration.QueuePosition);
        Assert.Equal(20, registration.EstimatedWaitMinutes);
        Assert.True(registration.IsModelUnavailable);
    }

    private static async Task EnsureCreatedAsync(DbContextOptions<AppDbContext> options)
    {
        await using var context = new AppDbContext(options);
        await context.Database.EnsureCreatedAsync();
    }

    private sealed class TestDbContextFactory : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> _options;

        public TestDbContextFactory(DbContextOptions<AppDbContext> options)
        {
            _options = options;
        }

        public AppDbContext CreateDbContext()
        {
            return new AppDbContext(_options);
        }

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(CreateDbContext());
        }
    }

    private sealed class FakeClock : ISystemClock
    {
        private readonly DateTime _now;

        public FakeClock(DateTime now)
        {
            _now = now;
        }

        public DateTime UtcNow => _now;
    }
}
