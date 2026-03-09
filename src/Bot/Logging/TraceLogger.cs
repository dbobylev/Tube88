using System.Text.Json;
using Bot.Persistence;
using Bot.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Bot.Logging;

public sealed class TraceLogger : ITraceLogger
{
    private const string InfoLevel = "INFO";
    private const string ErrorLevel = "ERROR";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly ISystemClock _clock;

    public TraceLogger(IDbContextFactory<AppDbContext> dbContextFactory, ISystemClock clock)
    {
        _dbContextFactory = dbContextFactory;
        _clock = clock;
    }

    public Task InfoAsync(
        string component,
        string message,
        string? traceId = null,
        Guid? requestId = null,
        object? details = null,
        CancellationToken cancellationToken = default)
    {
        return WriteAsync(InfoLevel, component, message, null, traceId, requestId, details, cancellationToken);
    }

    public Task ErrorAsync(
        string component,
        string message,
        Exception exception,
        string? traceId = null,
        Guid? requestId = null,
        object? details = null,
        CancellationToken cancellationToken = default)
    {
        return WriteAsync(ErrorLevel, component, message, exception, traceId, requestId, details, cancellationToken);
    }

    private async Task WriteAsync(
        string level,
        string component,
        string message,
        Exception? exception,
        string? traceId,
        Guid? requestId,
        object? details,
        CancellationToken cancellationToken)
    {
        var effectiveTraceId = string.IsNullOrWhiteSpace(traceId)
            ? Guid.NewGuid().ToString("N")
            : traceId;

        var exceptionDetails = BuildExceptionDetails(exception);
        var consoleContext = new
        {
            traceId = effectiveTraceId,
            requestId,
            component,
            details,
            exception = exceptionDetails
        };

        if (exception is null)
        {
            JsonLog.Info(message, consoleContext);
        }
        else
        {
            JsonLog.Error(message, exception, consoleContext);
        }

        try
        {
            await using var dbContext = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
            dbContext.TraceLogs.Add(new TraceLogEntity
            {
                TraceId = effectiveTraceId,
                RequestId = requestId,
                Level = level,
                Component = component,
                Message = message,
                DetailsJson = BuildDetailsJson(details, exceptionDetails),
                CreatedAt = _clock.UtcNow
            });

            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            JsonLog.Error(
                "trace_log_persist_failed",
                ex,
                new
                {
                    traceId = effectiveTraceId,
                    component,
                    message
                });
        }
    }

    private static object? BuildExceptionDetails(Exception? exception)
    {
        return exception is null
            ? null
            : new
            {
                type = exception.GetType().FullName,
                exception.Message,
                exception.StackTrace
            };
    }

    private static string? BuildDetailsJson(object? details, object? exceptionDetails)
    {
        if (details is null && exceptionDetails is null)
        {
            return null;
        }

        return JsonSerializer.Serialize(
            new
            {
                context = details,
                exception = exceptionDetails
            },
            JsonOptions);
    }
}
