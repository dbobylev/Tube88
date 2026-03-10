using System.Net;
using Bot.Summary;

namespace Bot.Tests;

public sealed class OllamaErrorMapperTests
{
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    [InlineData((HttpStatusCode)429)]
    public void FromHttpStatus_ReturnsModelUnavailable_ForTransientStatuses(HttpStatusCode statusCode)
    {
        var code = OllamaErrorMapper.FromHttpStatus(statusCode);

        Assert.Equal(AiSummaryErrorCode.ModelUnavailable, code);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.NotFound)]
    public void FromHttpStatus_ReturnsProviderFailed_ForNonTransientStatuses(HttpStatusCode statusCode)
    {
        var code = OllamaErrorMapper.FromHttpStatus(statusCode);

        Assert.Equal(AiSummaryErrorCode.ProviderFailed, code);
    }
}
