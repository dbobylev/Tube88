using Bot.Persistence;

namespace Bot.Tests;

public sealed class PostgresRequestRepositoryTests
{
    [Fact]
    public async Task CreatePendingRequestAsync_WritesRequestAndExpectedEvents()
    {
        var fakeExecutor = new FakeSqlExecutor();
        var fixedNow = new DateTime(2026, 3, 9, 12, 0, 0, DateTimeKind.Utc);
        var repository = new PostgresRequestRepository(fakeExecutor, new FakeClock(fixedNow));

        var requestId = await repository.CreatePendingRequestAsync(
            telegramUserId: 1001,
            videoUrl: "https://youtu.be/dQw4w9WgXcQ",
            videoId: "dQw4w9WgXcQ",
            traceId: "trace-123",
            cancellationToken: CancellationToken.None);

        Assert.NotEqual(Guid.Empty, requestId);
        Assert.Equal(3, fakeExecutor.Statements.Count);

        var requestInsert = fakeExecutor.Statements[0];
        Assert.Contains("summary_requests", requestInsert.Sql, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Pending", requestInsert.Parameters["status"]);
        Assert.Equal("trace-123", requestInsert.Parameters["trace_id"]);

        var event1 = fakeExecutor.Statements[1];
        var event2 = fakeExecutor.Statements[2];
        Assert.Equal("RequestCreated", event1.Parameters["event_type"]);
        Assert.Equal("WorkerQueued", event2.Parameters["event_type"]);
    }

    private sealed class FakeSqlExecutor : ISqlExecutor
    {
        public List<SqlStatement> Statements { get; } = [];

        public async Task ExecuteInTransactionAsync(Func<ISqlSession, Task> action, CancellationToken cancellationToken)
        {
            var session = new FakeSqlSession(Statements);
            await action(session);
        }
    }

    private sealed class FakeSqlSession : ISqlSession
    {
        private readonly List<SqlStatement> _statements;

        public FakeSqlSession(List<SqlStatement> statements)
        {
            _statements = statements;
        }

        public Task<int> ExecuteAsync(SqlStatement statement, CancellationToken cancellationToken)
        {
            _statements.Add(statement);
            return Task.FromResult(1);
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
