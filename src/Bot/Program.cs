using Bot;
using Bot.Configuration;
using Bot.Logging;
using Bot.Persistence;
using Bot.Summary;
using Bot.Subtitles;
using Bot.Telegram;
using Bot.Worker;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Telegram.Bot;

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, args) =>
{
    args.Cancel = true;
    cancellation.Cancel();
};

var builder = Host.CreateApplicationBuilder(args);
var dotEnvPath = Path.Combine(builder.Environment.ContentRootPath, ".env");
builder.Configuration.AddInMemoryCollection(DotEnvLoader.Load(dotEnvPath));

var settings = AppSettings.FromConfiguration(builder.Configuration);
builder.Services.AddSingleton(settings);
builder.Services.AddDbContextFactory<AppDbContext>(options =>
    options.UseNpgsql(settings.PostgresConnectionString));
builder.Services
    .AddOptions<YtDlpOptions>()
    .Bind(builder.Configuration.GetSection("YtDlp"));
builder.Services
    .AddOptions<OllamaOptions>()
    .Bind(builder.Configuration.GetSection("Ollama"));
builder.Services
    .AddOptions<WorkerOptions>()
    .Bind(builder.Configuration.GetSection("Worker"));
builder.Services
    .AddOptions<TelegramFormattingOptions>()
    .Bind(builder.Configuration.GetSection("TelegramFormatting"))
    .Validate(options => Enum.IsDefined(options.SummaryDeliveryMode), "SummaryDeliveryMode must be Legacy or Rich.")
    .ValidateOnStart();
builder.Services.AddSingleton<ISystemClock, SystemClock>();
builder.Services.AddSingleton<IRequestRepository, PostgresRequestRepository>();
builder.Services.AddSingleton<ITraceLogger, TraceLogger>();
builder.Services.AddSingleton<IExternalProcessRunner, ExternalProcessRunner>();
builder.Services.AddSingleton<IYoutubeVideoMetadataProvider, YtDlpVideoMetadataProvider>();
builder.Services.AddSingleton<ISubtitleProvider, YtDlpSubtitleProvider>();
builder.Services.AddHttpClient(OllamaSummaryProvider.HttpClientName, client =>
{
    client.Timeout = Timeout.InfiniteTimeSpan;
});
builder.Services.AddSingleton<IAiSummaryProvider, OllamaSummaryProvider>();
builder.Services.AddSingleton<ITelegramBotClient>(_ => new TelegramBotClient(settings.TelegramBotToken));
builder.Services.AddSingleton<ITelegramSdkClient, TelegramBotSdkClient>();
builder.Services.AddSingleton<ITelegramMarkdownFormatter, PythonTelegramMarkdownFormatter>();
builder.Services.AddSingleton<ITelegramSummaryMessageBuilder, TelegramSummaryMessageBuilder>();
builder.Services.AddSingleton<TelegramBotGateway>();
builder.Services.AddSingleton<ITelegramUpdateSource>(sp => sp.GetRequiredService<TelegramBotGateway>());
builder.Services.AddSingleton<ITelegramNotifier>(sp => sp.GetRequiredService<TelegramBotGateway>());
builder.Services.AddSingleton<TelegramBotRunner>();
builder.Services.AddHostedService<SummaryWorker>();

using var host = builder.Build();

var dbContextFactory = host.Services.GetRequiredService<IDbContextFactory<AppDbContext>>();
await using (var migrationContext = await dbContextFactory.CreateDbContextAsync(cancellation.Token))
{
    await migrationContext.Database.MigrateAsync(cancellation.Token);
}

var runner = host.Services.GetRequiredService<TelegramBotRunner>();
var traceLogger = host.Services.GetRequiredService<ITraceLogger>();
var serviceTraceId = Guid.NewGuid().ToString("N");
await traceLogger.InfoAsync(
    component: "bot.program",
    message: "service_starting",
    traceId: serviceTraceId,
    details: new { settings.PollTimeoutSeconds, settings.PollErrorDelaySeconds },
    cancellationToken: CancellationToken.None);

await host.StartAsync(cancellation.Token);

try
{
    await runner.RunAsync(cancellation.Token);
}
finally
{
    await host.StopAsync(CancellationToken.None);
    await traceLogger.InfoAsync(
        component: "bot.program",
        message: "service_stopped",
        traceId: serviceTraceId,
        cancellationToken: CancellationToken.None);
}
