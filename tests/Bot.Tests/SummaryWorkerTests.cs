using Bot.Logging;
using Bot.Persistence;
using Bot.Summary;
using Bot.Subtitles;
using Bot.Worker;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Bot.Tests;

public sealed class SummaryWorkerTests
{
    [Fact]
    public async Task Worker_CompletesPendingRequest_AndPersistsContentAndEvents()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await EnsureCreatedAsync(options);

        var fixedNow = new DateTime(2026, 3, 10, 12, 0, 0, DateTimeKind.Utc);
        var repository = new PostgresRequestRepository(new TestDbContextFactory(options), new FakeClock(fixedNow));
        var requestId = await repository.CreatePendingRequestAsync(
            telegramUserId: 1001,
            videoUrl: "https://youtu.be/dQw4w9WgXcQ",
            videoId: "dQw4w9WgXcQ",
            traceId: "trace-123",
            cancellationToken: CancellationToken.None);

        var traceLogger = new TestTraceLogger();
        using var worker = new SummaryWorker(
            repository,
            new TestSubtitleProvider(new SubtitleResult("subtitle text", "en", "auto", "<xml/>")),
            new TestAiSummaryProvider(new SummaryResult("summary text", "llama3", "ollama", "v1")),
            traceLogger,
            new FakeClock(fixedNow),
            Options.Create(new WorkerOptions
            {
                PollIntervalMs = 10,
                BatchSize = 1,
                MaxRetryCount = 3,
                RetryBaseDelayMs = 200
            }));

        await worker.StartAsync(CancellationToken.None);

        try
        {
            await WaitForStatusAsync(options, requestId, "Completed");
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        await using var verifyContext = new AppDbContext(options);
        var request = await verifyContext.SummaryRequests.SingleAsync(x => x.Id == requestId);
        var content = await verifyContext.SummaryContents.SingleAsync(x => x.RequestId == requestId);
        var events = await verifyContext.RequestEvents
            .Where(x => x.RequestId == requestId)
            .Select(x => x.EventType)
            .ToListAsync();

        Assert.Equal("Completed", request.Status);
        Assert.Equal("subtitle text", content.SubtitleText);
        Assert.Equal("summary text", content.SummaryText);
        Assert.Equal("en", content.Language);
        Assert.Equal("auto", content.SubtitleSource);
        Assert.Contains("WorkerPicked", events);
        Assert.Contains("SubtitlesFetched", events);
        Assert.Contains("SummaryGenerated", events);
        Assert.Contains(traceLogger.Entries, x => x.Message == "subtitle_fetch_started" && x.RequestId == requestId);
        Assert.Contains(traceLogger.Entries, x => x.Message == "summary_generation_completed" && x.RequestId == requestId);
        Assert.Contains(traceLogger.Entries, x => x.Message == "request_completed" && x.RequestId == requestId);
    }

    [Fact]
    public async Task Worker_MapsModelUnavailable_ToWaitingModel()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await EnsureCreatedAsync(options);

        var fixedNow = new DateTime(2026, 3, 10, 13, 0, 0, DateTimeKind.Utc);
        var repository = new PostgresRequestRepository(new TestDbContextFactory(options), new FakeClock(fixedNow));
        var requestId = await repository.CreatePendingRequestAsync(
            telegramUserId: 1001,
            videoUrl: "https://youtu.be/dQw4w9WgXcQ",
            videoId: "dQw4w9WgXcQ",
            traceId: "trace-456",
            cancellationToken: CancellationToken.None);

        using var worker = new SummaryWorker(
            repository,
            new TestSubtitleProvider(new SubtitleResult("subtitle text", "ru", "auto", "<xml/>")),
            new TestAiSummaryProvider(new AiSummaryProviderException(AiSummaryErrorCode.ModelUnavailable, "model unavailable")),
            new TestTraceLogger(),
            new FakeClock(fixedNow),
            Options.Create(new WorkerOptions
            {
                PollIntervalMs = 10,
                BatchSize = 1,
                MaxRetryCount = 3,
                RetryBaseDelayMs = 200
            }));

        await worker.StartAsync(CancellationToken.None);

        try
        {
            await WaitForStatusAsync(options, requestId, "WaitingModel");
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        await using var verifyContext = new AppDbContext(options);
        var request = await verifyContext.SummaryRequests.SingleAsync(x => x.Id == requestId);
        var events = await verifyContext.RequestEvents
            .Where(x => x.RequestId == requestId)
            .Select(x => x.EventType)
            .ToListAsync();

        Assert.Equal("WaitingModel", request.Status);
        Assert.Equal(1, request.RetryCount);
        Assert.Equal(fixedNow.AddMilliseconds(200), request.NextRetryAt);
        Assert.Equal("model unavailable", request.LastModelError);
        Assert.Contains("ModelUnavailable", events);
        Assert.Contains("RetryScheduled", events);
    }

    [Fact]
    public async Task Worker_MapsSubtitleFailure_ToFailed()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await EnsureCreatedAsync(options);

        var fixedNow = new DateTime(2026, 3, 10, 14, 0, 0, DateTimeKind.Utc);
        var repository = new PostgresRequestRepository(new TestDbContextFactory(options), new FakeClock(fixedNow));
        var requestId = await repository.CreatePendingRequestAsync(
            telegramUserId: 1001,
            videoUrl: "https://youtu.be/dQw4w9WgXcQ",
            videoId: "dQw4w9WgXcQ",
            traceId: "trace-789",
            cancellationToken: CancellationToken.None);

        var traceLogger = new TestTraceLogger();
        using var worker = new SummaryWorker(
            repository,
            new TestSubtitleProvider(new SubtitleProviderException(SubtitleErrorCode.NoSubtitles, "no subtitles")),
            new TestAiSummaryProvider(new SummaryResult("unused", "llama3", "ollama", "v1")),
            traceLogger,
            new FakeClock(fixedNow),
            Options.Create(new WorkerOptions
            {
                PollIntervalMs = 10,
                BatchSize = 1,
                MaxRetryCount = 3,
                RetryBaseDelayMs = 200
            }));

        await worker.StartAsync(CancellationToken.None);

        try
        {
            await WaitForStatusAsync(options, requestId, "Failed");
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        await using var verifyContext = new AppDbContext(options);
        var request = await verifyContext.SummaryRequests.SingleAsync(x => x.Id == requestId);
        var content = await verifyContext.SummaryContents.SingleOrDefaultAsync(x => x.RequestId == requestId);
        var events = await verifyContext.RequestEvents
            .Where(x => x.RequestId == requestId)
            .Select(x => x.EventType)
            .ToListAsync();

        Assert.Equal("Failed", request.Status);
        Assert.Equal("subtitle.no_subtitles", request.ErrorCode);
        Assert.Equal("no subtitles", request.ErrorMessage);
        Assert.Null(content);
        Assert.Contains("NonRecoverableError", events);
        Assert.Contains(traceLogger.Entries, x => x.Message == "request_failed" && x.RequestId == requestId);
    }

    private static async Task EnsureCreatedAsync(DbContextOptions<AppDbContext> options)
    {
        await using var context = new AppDbContext(options);
        await context.Database.EnsureCreatedAsync();
    }

    private static async Task WaitForStatusAsync(DbContextOptions<AppDbContext> options, Guid requestId, string expectedStatus)
    {
        var timeoutAt = DateTime.UtcNow.AddSeconds(3);
        while (DateTime.UtcNow < timeoutAt)
        {
            await using var context = new AppDbContext(options);
            var request = await context.SummaryRequests.SingleAsync(x => x.Id == requestId);
            if (string.Equals(request.Status, expectedStatus, StringComparison.Ordinal))
            {
                return;
            }

            await Task.Delay(20);
        }

        throw new TimeoutException($"Request {requestId} did not reach status '{expectedStatus}'.");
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

    private sealed class TestSubtitleProvider : ISubtitleProvider
    {
        private readonly SubtitleResult? _result;
        private readonly Exception? _exception;

        public TestSubtitleProvider(SubtitleResult result)
        {
            _result = result;
        }

        public TestSubtitleProvider(Exception exception)
        {
            _exception = exception;
        }

        public Task<SubtitleResult> GetAutoSubtitlesAsync(string videoUrl, CancellationToken cancellationToken)
        {
            if (_exception is not null)
            {
                return Task.FromException<SubtitleResult>(_exception);
            }

            return Task.FromResult(_result!);
        }
    }

    private sealed class TestAiSummaryProvider : IAiSummaryProvider
    {
        private readonly SummaryResult? _result;
        private readonly Exception? _exception;

        public TestAiSummaryProvider(SummaryResult result)
        {
            _result = result;
        }

        public TestAiSummaryProvider(Exception exception)
        {
            _exception = exception;
        }

        public Task<SummaryResult> GenerateSummaryAsync(string subtitleText, string? language, CancellationToken cancellationToken)
        {
            if (_exception is not null)
            {
                return Task.FromException<SummaryResult>(_exception);
            }

            return Task.FromResult(_result!);
        }
    }

    private sealed class TestTraceLogger : ITraceLogger
    {
        public List<TraceEntry> Entries { get; } = [];

        public Task InfoAsync(
            string component,
            string message,
            string? traceId = null,
            Guid? requestId = null,
            object? details = null,
            CancellationToken cancellationToken = default)
        {
            Entries.Add(new TraceEntry("INFO", component, message, traceId, requestId));
            return Task.CompletedTask;
        }

        public Task ErrorAsync(
            string component,
            string message,
            Exception exception,
            string? traceId = null,
            Guid? requestId = null,
            object? details = null,
            CancellationToken cancellationToken = default)
        {
            Entries.Add(new TraceEntry("ERROR", component, message, traceId, requestId));
            return Task.CompletedTask;
        }
    }

    private sealed record TraceEntry(string Level, string Component, string Message, string? TraceId, Guid? RequestId);
}
