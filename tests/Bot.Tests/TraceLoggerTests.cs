using Bot.Logging;
using Bot.Persistence;
using Bot.Persistence.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Bot.Tests;

public sealed class TraceLoggerTests
{
    [Fact]
    public async Task InfoAsync_PersistsTraceLogToDatabase()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await using (var setupContext = new AppDbContext(options))
        {
            await setupContext.Database.EnsureCreatedAsync();
        }

        var fixedNow = new DateTime(2026, 3, 9, 13, 0, 0, DateTimeKind.Utc);
        var logger = new TraceLogger(new TestDbContextFactory(options), new FakeClock(fixedNow));
        var traceId = "trace-abc";
        var requestId = Guid.NewGuid();

        await using (var seedContext = new AppDbContext(options))
        {
            seedContext.SummaryRequests.Add(new SummaryRequestEntity
            {
                Id = requestId,
                TelegramUserId = "1001",
                VideoUrl = "https://youtu.be/dQw4w9WgXcQ",
                VideoId = "dQw4w9WgXcQ",
                Status = "Pending",
                TraceId = traceId,
                RetryCount = 0,
                CreatedAt = fixedNow,
                UpdatedAt = fixedNow
            });
            await seedContext.SaveChangesAsync();
        }

        await logger.InfoAsync(
            component: "bot.telegram_runner",
            message: "request_created",
            traceId: traceId,
            requestId: requestId,
            details: new { videoId = "dQw4w9WgXcQ" },
            cancellationToken: CancellationToken.None);

        await using var verifyContext = new AppDbContext(options);
        var log = await verifyContext.TraceLogs.SingleAsync();

        Assert.Equal(traceId, log.TraceId);
        Assert.Equal(requestId, log.RequestId);
        Assert.Equal("INFO", log.Level);
        Assert.Equal("bot.telegram_runner", log.Component);
        Assert.Equal("request_created", log.Message);
        Assert.Equal(fixedNow, log.CreatedAt);
        Assert.Contains("\"context\":", log.DetailsJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ErrorAsync_PersistsInnerExceptionDetails()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await using (var setupContext = new AppDbContext(options))
        {
            await setupContext.Database.EnsureCreatedAsync();
        }

        var fixedNow = new DateTime(2026, 3, 9, 13, 0, 0, DateTimeKind.Utc);
        var logger = new TraceLogger(new TestDbContextFactory(options), new FakeClock(fixedNow));
        var exception = new InvalidOperationException("outer failure", new Exception("inner failure"));

        await logger.ErrorAsync(
            component: "worker.subtitle_provider.yt_dlp",
            message: "yt_dlp_failed",
            exception: exception,
            traceId: "trace-error",
            cancellationToken: CancellationToken.None);

        await using var verifyContext = new AppDbContext(options);
        var log = await verifyContext.TraceLogs.SingleAsync();

        Assert.Contains("\"message\":\"outer failure\"", log.DetailsJson, StringComparison.Ordinal);
        Assert.Contains("\"innerException\":", log.DetailsJson, StringComparison.Ordinal);
        Assert.Contains("\"message\":\"inner failure\"", log.DetailsJson, StringComparison.Ordinal);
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
