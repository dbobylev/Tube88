using System.Net;
using System.Text;
using System.Text.Json;
using Bot.Logging;
using Bot.Subtitles;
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

        var result = await provider.GenerateSummaryAsync("subtitle text", "en", "trace-123", CancellationToken.None);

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
            provider.GenerateSummaryAsync("subtitle text", "en", "trace-timeout", CancellationToken.None));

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
            provider.GenerateSummaryAsync("subtitle text", "en", "trace-server-error", CancellationToken.None));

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
            provider.GenerateSummaryAsync("subtitle text", "en", "trace-connection", CancellationToken.None));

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
            provider.GenerateSummaryAsync("subtitle text", "en", "trace-invalid-response", CancellationToken.None));

        Assert.Equal(AiSummaryErrorCode.InvalidResponse, ex.Code);
    }

    [Fact]
    public async Task GenerateSummaryAsync_SplitsLongTranscript_AndMergesPartialSummaries()
    {
        var prompts = new List<string>();
        var responseIndex = 0;
        var firstChunk = new string('A', 80);
        var secondChunk = new string('B', 80);
        var transcript = $"{firstChunk}\n{secondChunk}";

        var provider = CreateProvider(
            handler: new DelegateHttpMessageHandler(async (request, _) =>
            {
                var payload = await request.Content!.ReadAsStringAsync();
                using var document = JsonDocument.Parse(payload);
                var prompt = document.RootElement.GetProperty("prompt").GetString();
                prompts.Add(prompt!);

                responseIndex++;
                var responseText = responseIndex switch
                {
                    1 => "private reasoning</think> s1",
                    2 => "s2",
                    3 => "final merged summary",
                    _ => throw new InvalidOperationException($"Unexpected request #{responseIndex}.")
                };

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        $$"""{"response":"{{responseText}}"}""",
                        Encoding.UTF8,
                        "application/json")
                };
            }),
            options: new OllamaOptions
            {
                BaseUrl = "http://192.168.1.50:11434",
                MaxInputBytes = Encoding.UTF8.GetByteCount(firstChunk),
                RetryCount = 0
            });

        var result = await provider.GenerateSummaryAsync(transcript, "en", "trace-chunked", CancellationToken.None);

        Assert.Equal("final merged summary", result.SummaryText);
        Assert.Equal(3, prompts.Count);
        Assert.Contains(firstChunk, prompts[0], StringComparison.Ordinal);
        Assert.Contains(secondChunk, prompts[1], StringComparison.Ordinal);
        Assert.Contains("s1", prompts[2], StringComparison.Ordinal);
        Assert.Contains("s2", prompts[2], StringComparison.Ordinal);
        Assert.DoesNotContain("private reasoning", prompts[2], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("qwen3.8-27b-iq2-s-text:32k", "qwen3.8-tokenizer.json", 49_152, 14_000, 1)]
    [InlineData("qwen3.8-27b-iq2-s-text:32k", "qwen3.8-tokenizer.json", 49_152, 48_000, 5)]
    [InlineData("qwen4-35b-a3b-ud-iq2-xs:64k", "qwen4-tokenizer.json", 65_536, 34_000, 1)]
    [InlineData("qwen4-35b-a3b-ud-iq2-xs:64k", "qwen4-tokenizer.json", 65_536, 48_000, 5)]
    public async Task GenerateSummaryAsync_UsesOneGenerationOnlyWhenRenderedPromptFits(
        string model, string tokenizerFile, int contextTokens, int promptTokens, int expectedGenerations)
    {
        var transcript = new string('界', 36_000);
        var prompts = new List<string>();
        var renderRequests = 0;
        var tokenizer = new TestTokenizer(promptTokens);
        var provider = CreateProvider(
            new DelegateHttpMessageHandler(async (request, _) =>
            {
                using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
                var body = document.RootElement;
                var prompt = body.GetProperty("prompt").GetString()!;
                if (body.TryGetProperty("_debug_render_only", out var renderOnly) && renderOnly.GetBoolean())
                {
                    renderRequests++;
                    if (renderRequests == 1)
                    {
                        Assert.Contains(transcript, prompt, StringComparison.Ordinal);
                    }
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent("""{"_debug_info":{"rendered_template":"Qwen rendered prompt"}}""")
                    };
                }

                prompts.Add(prompt);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"response":"reasoning</think> final summary","done_reason":"stop"}""")
                };
            }),
            new OllamaOptions
            {
                Model = model,
                ContextTokens = contextTokens,
                MaxOutputTokens = 16_384,
                RetryCount = 0
            },
            processRunner: tokenizer);

        var result = await provider.GenerateSummaryAsync(transcript, "zh", "trace-budget", CancellationToken.None);

        Assert.True(renderRequests >= 1);
        Assert.Equal("Qwen rendered prompt", tokenizer.Input);
        Assert.Equal(tokenizerFile, tokenizer.TokenizerFile);
        Assert.Equal(expectedGenerations, prompts.Count);
        Assert.Equal(transcript.Length, prompts.Sum(prompt => prompt.Count(character => character == '界')));
        Assert.All(prompts, prompt => Assert.DoesNotContain("reasoning</think>", prompt, StringComparison.Ordinal));
        Assert.Equal("final summary", result.SummaryText);
    }

    [Fact]
    public async Task GenerateSummaryAsync_StopsWhenCondensationProducesLongerSummaries()
    {
        var fragmentSummary = new string('s', 1_800);
        var requests = 0;
        var condenseRequests = 0;
        var provider = CreateProvider(
            new DelegateHttpMessageHandler(async (request, _) =>
            {
                using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
                requests++;
                var prompt = document.RootElement.GetProperty("prompt").GetString()!;
                var response = fragmentSummary;
                if (prompt.StartsWith("Сожми резюме", StringComparison.Ordinal))
                {
                    condenseRequests++;
                    Assert.Contains(fragmentSummary, prompt, StringComparison.Ordinal);
                    response += " extra";
                }

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(new { response, done_reason = "stop" }))
                };
            }),
            new OllamaOptions { MaxInputBytes = 3_000, RetryCount = 0 });

        var exception = await Assert.ThrowsAsync<AiSummaryProviderException>(() =>
            provider.GenerateSummaryAsync(new string('a', 4_800), "en", "trace-stalled", CancellationToken.None));

        Assert.Contains("Failed to compact", exception.Message, StringComparison.Ordinal);
        Assert.Equal(2, condenseRequests);
        Assert.Equal(4, requests);
    }

    [Fact]
    public async Task GenerateSummaryAsync_PlansLongTranscriptAndFinalMergeByTokens()
    {
        var transcript = new string('界', 134_040);
        var fragmentSummary = new string('s', 13_000);
        var transcriptPrompts = new List<string>();
        var mergePrompts = new List<string>();
        var tokenizer = new TestTokenizer(prompt =>
            prompt.Count(character => character == '界') / 2 + prompt.Length / 5);
        var provider = CreateProvider(
            new DelegateHttpMessageHandler(async (request, _) =>
            {
                using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
                var body = document.RootElement;
                var prompt = body.GetProperty("prompt").GetString()!;
                if (body.TryGetProperty("_debug_render_only", out var renderOnly) && renderOnly.GetBoolean())
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(JsonSerializer.Serialize(new
                        {
                            _debug_info = new { rendered_template = prompt }
                        }))
                    };
                }

                var isTranscript = prompt.Contains('界');
                if (isTranscript)
                {
                    transcriptPrompts.Add(prompt);
                }
                else
                {
                    Assert.Contains("Частичные резюме:", prompt, StringComparison.Ordinal);
                    mergePrompts.Add(prompt);
                }

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(new
                    {
                        response = isTranscript ? fragmentSummary : "final summary",
                        done_reason = "stop"
                    }))
                };
            }),
            new OllamaOptions
            {
                Model = "qwen3.8-27b-iq2-s-text:32k",
                ContextTokens = 49_152,
                MaxOutputTokens = 16_384,
                MaxInputBytes = 200_000,
                RetryCount = 0
            },
            processRunner: tokenizer);

        var result = await provider.GenerateSummaryAsync(transcript, "zh", "trace-long", CancellationToken.None);

        Assert.Equal("final summary", result.SummaryText);
        Assert.Equal(4, transcriptPrompts.Count);
        Assert.Equal(transcript.Length, transcriptPrompts.Sum(prompt => prompt.Count(character => character == '界')));
        var merge = Assert.Single(mergePrompts);
        Assert.Equal(4 * fragmentSummary.Length, merge.Count(character => character == 's'));
        Assert.Equal(5, tokenizer.Requests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("low")]
    public async Task GenerateSummaryAsync_ReservesContextForEveryRequest_WithoutDroppingTranscriptText(string? thinkingLevel)
    {
        const int contextTokens = 32768;
        const int outputTokens = 6144;
        var transcript = new string('界', 20_000);
        var transcriptCharactersSent = 0;
        var transcriptRequests = 0;
        var mergeRequests = 0;
        var provider = CreateProvider(
            new DelegateHttpMessageHandler(async (request, _) =>
            {
                using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
                var payload = document.RootElement;
                var options = payload.GetProperty("options");
                var prompt = payload.GetProperty("prompt").GetString()!;
                Assert.Equal(contextTokens, options.GetProperty("num_ctx").GetInt32());
                Assert.Equal(outputTokens, options.GetProperty("num_predict").GetInt32());
                Assert.False(payload.GetProperty("truncate").GetBoolean());
                Assert.False(payload.GetProperty("shift").GetBoolean());
                var hasThinkingLevel = payload.TryGetProperty("think", out var think);
                Assert.Equal(thinkingLevel is not null, hasThinkingLevel);
                if (hasThinkingLevel)
                {
                    Assert.Equal(thinkingLevel, think.GetString());
                }

                Assert.InRange(Encoding.UTF8.GetByteCount(prompt) + outputTokens, 1, contextTokens - 512);

                var transcriptCharacters = prompt.Count(character => character == '界');
                if (transcriptCharacters > 0)
                {
                    transcriptRequests++;
                    transcriptCharactersSent += transcriptCharacters;
                }
                else
                {
                    mergeRequests++;
                }

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"response":"summary","done":true,"done_reason":"stop"}""")
                };
            }),
            new OllamaOptions { MaxInputBytes = 200_000, RetryCount = 0, ThinkingLevel = thinkingLevel });

        await provider.GenerateSummaryAsync(transcript, "zh", "trace-context", CancellationToken.None);

        Assert.True(transcriptRequests > 1);
        Assert.Equal(1, mergeRequests);
        Assert.Equal(transcript.Length, transcriptCharactersSent);
    }

    [Fact]
    public async Task GenerateSummaryAsync_RejectsPartialAnswer_WhenOllamaStopsAtTokenLimit()
    {
        var provider = CreateProvider(
            new DelegateHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"response":"partial summary","done":true,"done_reason":"length"}""")
            })),
            new OllamaOptions { RetryCount = 0 });

        var exception = await Assert.ThrowsAsync<AiSummaryProviderException>(() =>
            provider.GenerateSummaryAsync("subtitle text", "en", "trace-length", CancellationToken.None));

        Assert.Equal(AiSummaryErrorCode.InvalidResponse, exception.Code);
    }

    [Theory]
    [InlineData("stop", "ollama_summary_stage_completed")]
    [InlineData("length", "ollama_summary_stage_invalid_response")]
    public async Task GenerateSummaryAsync_LogsTokenUsageForCompletedAndLimitedResponses(string doneReason, string eventName)
    {
        var logger = new TestTraceLogger();
        var provider = CreateProvider(
            new DelegateHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($$"""
                    {"response":"summary","done":true,"done_reason":"{{doneReason}}","prompt_eval_count":120,
                    "prompt_eval_cached_count":20,"eval_count":80,"eval_duration":2000000000}
                    """)
            })),
            new OllamaOptions { RetryCount = 0 },
            logger);

        if (doneReason == "length")
        {
            await Assert.ThrowsAsync<AiSummaryProviderException>(() =>
                provider.GenerateSummaryAsync("subtitle text", "en", "trace-usage", CancellationToken.None));
        }
        else
        {
            await provider.GenerateSummaryAsync("subtitle text", "en", "trace-usage", CancellationToken.None);
        }

        var details = JsonSerializer.SerializeToElement(Assert.Single(logger.Events, entry => entry.Message == eventName).Details);
        Assert.Equal(120, details.GetProperty("promptTokens").GetInt64());
        Assert.Equal(20, details.GetProperty("cachedPromptTokens").GetInt64());
        Assert.Equal(80, details.GetProperty("generatedTokens").GetInt64());
        Assert.Equal(200, details.GetProperty("totalTokens").GetInt64());
        Assert.Equal(2000d, details.GetProperty("generationMs").GetDouble());
        Assert.Equal(40d, details.GetProperty("generationTokensPerSecond").GetDouble());
        Assert.Equal(doneReason, details.GetProperty("doneReason").GetString());
    }

    private static OllamaSummaryProvider CreateProvider(
        HttpMessageHandler handler,
        OllamaOptions options,
        TestTraceLogger? logger = null,
        IExternalProcessRunner? processRunner = null)
    {
        var client = new HttpClient(handler)
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
        var factory = new TestHttpClientFactory(client);
        return new OllamaSummaryProvider(factory, Options.Create(options), logger ?? new TestTraceLogger(), processRunner);
    }

    private sealed class TestTokenizer(Func<string, int> count) : IExternalProcessRunner
    {
        public TestTokenizer(int count) : this(_ => count) { }

        public string? Input { get; private set; }
        public string? TokenizerFile { get; private set; }
        public int Requests { get; private set; }

        public Task<ProcessExecutionResult> RunAsync(
            string fileName,
            IReadOnlyList<string> arguments,
            TimeSpan timeout,
            CancellationToken cancellationToken,
            string? standardInput = null)
        {
            Input = standardInput;
            TokenizerFile = Path.GetFileName(arguments[^1]);
            Requests++;
            return Task.FromResult(new ProcessExecutionResult(0, count(standardInput!).ToString(), string.Empty, false));
        }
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
        public List<(string Message, object? Details)> Events { get; } = [];

        public Task InfoAsync(
            string component,
            string message,
            string? traceId = null,
            Guid? requestId = null,
            object? details = null,
            CancellationToken cancellationToken = default)
        {
            Events.Add((message, details));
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
            Events.Add((message, details));
            return Task.CompletedTask;
        }
    }
}
