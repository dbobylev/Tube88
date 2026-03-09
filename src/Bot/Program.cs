using Bot;
using Bot.Logging;
using Bot.Persistence;
using Bot.Telegram;
using Microsoft.EntityFrameworkCore;

var settings = AppSettings.FromEnvironment();
using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, args) =>
{
    args.Cancel = true;
    cancellation.Cancel();
};

var dbContextOptions = new DbContextOptionsBuilder<AppDbContext>()
    .UseNpgsql(settings.PostgresConnectionString)
    .Options;

await using (var migrationContext = new AppDbContext(dbContextOptions))
{
    await migrationContext.Database.MigrateAsync(cancellation.Token);
}

var dbContextFactory = new AppDbContextRuntimeFactory(dbContextOptions);
var repository = new PostgresRequestRepository(dbContextFactory, new SystemClock());

using var httpClient = new HttpClient
{
    Timeout = TimeSpan.FromSeconds(settings.HttpTimeoutSeconds)
};

var telegramClient = new TelegramBotApiClient(httpClient, settings.TelegramBotToken);
var runner = new TelegramBotRunner(telegramClient, repository, settings);

JsonLog.Info("service_starting", new { settings.PollTimeoutSeconds, settings.PollErrorDelaySeconds });
await runner.RunAsync(cancellation.Token);
JsonLog.Info("service_stopped");
