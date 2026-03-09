namespace Bot.Logging;

public interface ITraceLogger
{
    Task InfoAsync(
        string component,
        string message,
        string? traceId = null,
        Guid? requestId = null,
        object? details = null,
        CancellationToken cancellationToken = default);

    Task ErrorAsync(
        string component,
        string message,
        Exception exception,
        string? traceId = null,
        Guid? requestId = null,
        object? details = null,
        CancellationToken cancellationToken = default);
}
