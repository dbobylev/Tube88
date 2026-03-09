using Bot.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Bot.Tests;

public sealed class PostgresRequestRepositoryTests
{
    [Fact]
    public async Task CreatePendingRequestAsync_CreatesRequestAndExpectedEvents()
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

        var fixedNow = new DateTime(2026, 3, 9, 12, 0, 0, DateTimeKind.Utc);
        var dbContextFactory = new TestDbContextFactory(options);
        var repository = new PostgresRequestRepository(dbContextFactory, new FakeClock(fixedNow));

        var requestId = await repository.CreatePendingRequestAsync(
            telegramUserId: 1001,
            videoUrl: "https://youtu.be/dQw4w9WgXcQ",
            videoId: "dQw4w9WgXcQ",
            traceId: "trace-123",
            cancellationToken: CancellationToken.None);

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
        Assert.Equal(2, events.Count);
        Assert.Contains(events, x => x.EventType == "RequestCreated");
        Assert.Contains(events, x => x.EventType == "WorkerQueued");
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
