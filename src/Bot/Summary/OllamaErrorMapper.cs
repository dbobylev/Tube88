using System.Net;

namespace Bot.Summary;

public static class OllamaErrorMapper
{
    public static AiSummaryErrorCode FromHttpStatus(HttpStatusCode statusCode)
    {
        if ((int)statusCode >= 500 || statusCode == HttpStatusCode.TooManyRequests)
        {
            return AiSummaryErrorCode.ModelUnavailable;
        }

        return AiSummaryErrorCode.ProviderFailed;
    }

    public static bool IsTransient(AiSummaryErrorCode code)
    {
        return code is AiSummaryErrorCode.ModelUnavailable or AiSummaryErrorCode.Timeout;
    }
}
