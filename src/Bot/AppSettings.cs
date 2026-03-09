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
        return new AppSettings
        {
            TelegramBotToken = Require("TELEGRAM_BOT_TOKEN"),
            PostgresConnectionString = Require("POSTGRES_CONNECTION_STRING"),
            PollTimeoutSeconds = ParseInt("TELEGRAM_POLL_TIMEOUT_SECONDS", 30),
            PollErrorDelaySeconds = ParseInt("POLL_ERROR_DELAY_SECONDS", 3),
            HttpTimeoutSeconds = ParseInt("HTTP_TIMEOUT_SECONDS", 60)
        };
    }

    private static string Require(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Environment variable '{name}' is required.");
        }

        return value;
    }

    private static int ParseInt(string name, int fallback)
    {
        var value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        return int.TryParse(value, out var parsed) ? parsed : fallback;
    }
}
