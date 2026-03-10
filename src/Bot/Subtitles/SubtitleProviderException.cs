namespace Bot.Subtitles;

public sealed class SubtitleProviderException : Exception
{
    public SubtitleProviderException(SubtitleErrorCode code, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
    }

    public SubtitleErrorCode Code { get; }
}
