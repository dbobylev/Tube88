namespace Bot.Logging;

internal static class ExceptionDetailsBuilder
{
    public static object? Build(Exception? exception)
    {
        if (exception is null)
        {
            return null;
        }

        return new
        {
            type = exception.GetType().FullName,
            exception.Message,
            exception.StackTrace,
            innerException = Build(exception.InnerException)
        };
    }
}
