using System.Net;
using System.Text;
using Bot.Logging;
using Bot.Summary;
using Microsoft.Extensions.Options;

namespace Bot.Tests;

public sealed class OllamaSummaryProviderTests
{
    [Fact]
    public async Task GenerateSummaryAsync_ReturnsSummary_ForSuccessfulResponse()
    {
        var provider = CreateProvider(
            handler: new DelegateHttpMessageHandler((_, _) =>
            {
                var responseJson = """{"response":" concise summary "}""";
                var response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(responseJson, Encoding.UTF8, "application/json")
                };
                return Task.FromResult(response);
            }),
            options: new OllamaOptions
            {
                BaseUrl = "http://192.168.1.50:11434",
                Model = "llama3.1:8b",
                RetryCount = 0
            });

        var result = await provider.GenerateSummaryAsync("subtitle text", "en", CancellationToken.None);

        Assert.Equal("concise summary", result.SummaryText);
        Assert.Equal("llama3.1:8b", result.Model);
        Assert.Equal("ollama", result.Provider);
        Assert.Equal(SummaryPromptBuilder.PromptVersion, result.PromptVersion);
    }

    [Fact]
    public async Task GenerateSummaryAsync_ThrowsTimeout_WhenRequestTimesOut()
    {
        var provider = CreateProvider(
            handler: new DelegateHttpMessageHandler(async (_, token) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(5), token);
                return new HttpResponseMessage(HttpStatusCode.OK);
            }),
            options: new OllamaOptions
            {
                BaseUrl = "http://192.168.1.50:11434",
                TimeoutSeconds = 1,
                RetryCount = 0
            });

        var ex = await Assert.ThrowsAsync<AiSummaryProviderException>(() =>
            provider.GenerateSummaryAsync("subtitle text", "en", CancellationToken.None));

        Assert.Equal(AiSummaryErrorCode.Timeout, ex.Code);
    }

    [Fact]
    public async Task GenerateSummaryAsync_ThrowsModelUnavailable_WhenServerReturns500()
    {
        var provider = CreateProvider(
            handler: new DelegateHttpMessageHandler((_, _) =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.InternalServerError)
                {
                    Content = new StringContent("internal error")
                };
                return Task.FromResult(response);
            }),
            options: new OllamaOptions
            {
                BaseUrl = "http://192.168.1.50:11434",
                RetryCount = 0
            });

        var ex = await Assert.ThrowsAsync<AiSummaryProviderException>(() =>
            provider.GenerateSummaryAsync("subtitle text", "en", CancellationToken.None));

        Assert.Equal(AiSummaryErrorCode.ModelUnavailable, ex.Code);
    }

    [Fact]
    public async Task GenerateSummaryAsync_ThrowsModelUnavailable_WhenConnectionFails()
    {
        var provider = CreateProvider(
            handler: new DelegateHttpMessageHandler((_, _) =>
                throw new HttpRequestException("Connection refused")),
            options: new OllamaOptions
            {
                BaseUrl = "http://192.168.1.50:11434",
                RetryCount = 0
            });

        var ex = await Assert.ThrowsAsync<AiSummaryProviderException>(() =>
            provider.GenerateSummaryAsync("subtitle text", "en", CancellationToken.None));

        Assert.Equal(AiSummaryErrorCode.ModelUnavailable, ex.Code);
    }

    [Fact]
    public async Task GenerateSummaryAsync_ThrowsInvalidResponse_WhenResponseJsonIsInvalid()
    {
        var provider = CreateProvider(
            handler: new DelegateHttpMessageHandler((_, _) =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("not-json")
                };
                return Task.FromResult(response);
            }),
            options: new OllamaOptions
            {
                BaseUrl = "http://192.168.1.50:11434",
                RetryCount = 0
            });

        var ex = await Assert.ThrowsAsync<AiSummaryProviderException>(() =>
            provider.GenerateSummaryAsync("subtitle text", "en", CancellationToken.None));

        Assert.Equal(AiSummaryErrorCode.InvalidResponse, ex.Code);
    }

    private static OllamaSummaryProvider CreateProvider(HttpMessageHandler handler, OllamaOptions options)
    {
        var client = new HttpClient(handler)
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
        var factory = new TestHttpClientFactory(client);
        return new OllamaSummaryProvider(factory, Options.Create(options), new TestTraceLogger());
    }

    private sealed class DelegateHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;

        public DelegateHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return _handler(request, cancellationToken);
        }
    }

    private sealed class TestHttpClientFactory : IHttpClientFactory
    {
        private readonly HttpClient _client;

        public TestHttpClientFactory(HttpClient client)
        {
            _client = client;
        }

        public HttpClient CreateClient(string name)
        {
            return _client;
        }
    }

    private sealed class TestTraceLogger : ITraceLogger
    {
        public Task InfoAsync(
            string component,
            string message,
            string? traceId = null,
            Guid? requestId = null,
            object? details = null,
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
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
            return Task.CompletedTask;
        }
    }
}
