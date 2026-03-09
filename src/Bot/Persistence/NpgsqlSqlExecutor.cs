using Npgsql;

namespace Bot.Persistence;

public sealed class NpgsqlSqlExecutor : ISqlExecutor
{
    private readonly NpgsqlDataSource _dataSource;

    public NpgsqlSqlExecutor(NpgsqlDataSource dataSource)
    {
        _dataSource = dataSource;
    }

    public async Task ExecuteInTransactionAsync(Func<ISqlSession, Task> action, CancellationToken cancellationToken)
    {
        await using var connection = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        var session = new NpgsqlSqlSession(connection, transaction);
        await action(session);

        await transaction.CommitAsync(cancellationToken);
    }

    private sealed class NpgsqlSqlSession : ISqlSession
    {
        private readonly NpgsqlConnection _connection;
        private readonly NpgsqlTransaction _transaction;

        public NpgsqlSqlSession(NpgsqlConnection connection, NpgsqlTransaction transaction)
        {
            _connection = connection;
            _transaction = transaction;
        }

        public async Task<int> ExecuteAsync(SqlStatement statement, CancellationToken cancellationToken)
        {
            await using var command = new NpgsqlCommand(statement.Sql, _connection, _transaction);
            foreach (var pair in statement.Parameters)
            {
                command.Parameters.AddWithValue(pair.Key, pair.Value ?? DBNull.Value);
            }

            return await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
