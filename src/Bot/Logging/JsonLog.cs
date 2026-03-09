using System.Text.Json;

namespace Bot.Logging;

public static class JsonLog
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static void Info(string message, object? context = null)
    {
        Write("INFO", message, context, null);
    }

    public static void Error(string message, Exception ex, object? context = null)
    {
        Write("ERROR", message, context, ex);
    }

    private static void Write(string level, string message, object? context, Exception? ex)
    {
        var payload = new
        {
            timestamp = DateTimeOffset.UtcNow,
            level,
            message,
            context,
            exception = ex is null
                ? null
                : new
                {
                    ex.Message,
                    ex.StackTrace
                }
        };

        Console.WriteLine(JsonSerializer.Serialize(payload, Options));
    }
}
