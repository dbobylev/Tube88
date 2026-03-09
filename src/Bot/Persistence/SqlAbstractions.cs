namespace Bot.Persistence;

public sealed record SqlStatement(string Sql, IReadOnlyDictionary<string, object?> Parameters);

public interface ISqlSession
{
    Task<int> ExecuteAsync(SqlStatement statement, CancellationToken cancellationToken);
}

public interface ISqlExecutor
{
    Task ExecuteInTransactionAsync(Func<ISqlSession, Task> action, CancellationToken cancellationToken);
}
