using Microsoft.Extensions.Configuration;

namespace Bot;

public sealed class AppSettings
{
    public required string TelegramBotToken { get; init; }
    public required string PostgresConnectionString { get; init; }
    public int PollTimeoutSeconds { get; init; } = 30;
    public int PollErrorDelaySeconds { get; init; } = 3;
    public int HttpTimeoutSeconds { get; init; } = 60;

    public static AppSettings FromEnvironment()
    {
        var configuration = new ConfigurationBuilder()
            .AddEnvironmentVariables()
            .Build();

        return FromConfiguration(configuration);
    }

    public static AppSettings FromConfiguration(IConfiguration configuration)
    {
        return new AppSettings
        {
            TelegramBotToken = Require(configuration, "TELEGRAM_BOT_TOKEN"),
            PostgresConnectionString = Require(configuration, "POSTGRES_CONNECTION_STRING"),
            PollTimeoutSeconds = ParseInt(configuration, "TELEGRAM_POLL_TIMEOUT_SECONDS", 30),
            PollErrorDelaySeconds = ParseInt(configuration, "POLL_ERROR_DELAY_SECONDS", 3),
            HttpTimeoutSeconds = ParseInt(configuration, "HTTP_TIMEOUT_SECONDS", 60)
        };
    }

    private static string Require(IConfiguration configuration, string name)
    {
        var value = configuration[name];
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Environment variable '{name}' is required.");
        }

        return value;
    }

    private static int ParseInt(IConfiguration configuration, string name, int fallback)
    {
        var value = configuration[name];
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        return int.TryParse(value, out var parsed) ? parsed : fallback;
    }
}
