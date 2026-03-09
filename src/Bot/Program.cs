using Bot;
using Bot.Logging;
using Bot.Persistence;
using Bot.Telegram;
using Npgsql;

var settings = AppSettings.FromEnvironment();
using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, args) =>
{
    args.Cancel = true;
    cancellation.Cancel();
};

await using var dataSource = new NpgsqlDataSourceBuilder(settings.PostgresConnectionString).Build();
var migrationsDirectory = Path.Combine(AppContext.BaseDirectory, "Migrations");
await MigrationRunner.ApplyAsync(dataSource, migrationsDirectory, cancellation.Token);

var sqlExecutor = new NpgsqlSqlExecutor(dataSource);
var repository = new PostgresRequestRepository(sqlExecutor, new SystemClock());

using var httpClient = new HttpClient
{
    Timeout = TimeSpan.FromSeconds(settings.HttpTimeoutSeconds)
};

var telegramClient = new TelegramBotApiClient(httpClient, settings.TelegramBotToken);
var runner = new TelegramBotRunner(telegramClient, repository, settings);

JsonLog.Info("service_starting", new { settings.PollTimeoutSeconds, settings.PollErrorDelaySeconds });
await runner.RunAsync(cancellation.Token);
JsonLog.Info("service_stopped");
