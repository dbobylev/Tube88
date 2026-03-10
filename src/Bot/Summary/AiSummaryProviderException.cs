namespace Bot.Summary;

public sealed class AiSummaryProviderException : Exception
{
    public AiSummaryProviderException(AiSummaryErrorCode code, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
    }

    public AiSummaryErrorCode Code { get; }
}
