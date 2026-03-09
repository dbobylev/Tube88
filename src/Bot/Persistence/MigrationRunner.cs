using Npgsql;

namespace Bot.Persistence;

public static class MigrationRunner
{
    public static async Task ApplyAsync(NpgsqlDataSource dataSource, string migrationsDirectory, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(migrationsDirectory))
        {
            throw new DirectoryNotFoundException($"Migrations directory not found: {migrationsDirectory}");
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await EnsureMigrationsTableAsync(connection, cancellationToken);

        var migrationFiles = Directory
            .GetFiles(migrationsDirectory, "*.sql", SearchOption.TopDirectoryOnly)
            .OrderBy(Path.GetFileName, StringComparer.Ordinal)
            .ToList();

        foreach (var file in migrationFiles)
        {
            var version = Path.GetFileName(file);
            if (await IsAppliedAsync(connection, version, cancellationToken))
            {
                continue;
            }

            var sql = await File.ReadAllTextAsync(file, cancellationToken);

            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

            await using (var command = new NpgsqlCommand(sql, connection, transaction))
            {
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            await using (var insert = new NpgsqlCommand(
                             "INSERT INTO schema_migrations(version, applied_at) VALUES (@version, @applied_at)",
                             connection,
                             transaction))
            {
                insert.Parameters.AddWithValue("version", version);
                insert.Parameters.AddWithValue("applied_at", DateTime.UtcNow);
                await insert.ExecuteNonQueryAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }
    }

    private static async Task EnsureMigrationsTableAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        const string sql = """
            CREATE TABLE IF NOT EXISTS schema_migrations (
                version text PRIMARY KEY,
                applied_at timestamp NOT NULL
            );
            """;

        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<bool> IsAppliedAsync(NpgsqlConnection connection, string version, CancellationToken cancellationToken)
    {
        const string sql = "SELECT EXISTS(SELECT 1 FROM schema_migrations WHERE version = @version)";

        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("version", version);

        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result is bool exists && exists;
    }
}
