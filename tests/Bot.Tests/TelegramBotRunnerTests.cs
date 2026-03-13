using Bot.Persistence;
using Bot.Telegram;
using Bot.Logging;
using Telegram.Bot.Types.Enums;

namespace Bot.Tests;

public sealed class TelegramBotRunnerTests
{
    [Fact]
    public async Task RunAsync_CreatesRequestAndSendsConfirmation_ForValidYoutubeUrl()
    {
        using var cts = new CancellationTokenSource();

        var updateSource = new TestUpdateSource(
            [new TelegramInboundMessage(1, 2001, 1001, "https://youtu.be/dQw4w9WgXcQ")],
            cts);
        var notifier = new TestNotifier();
        var repository = new TestRepository();
        var traceLogger = new TestTraceLogger();
        var settings = new AppSettings
        {
            TelegramBotToken = "token",
            PostgresConnectionString = "Host=localhost;Database=test",
            PollTimeoutSeconds = 1,
            PollErrorDelaySeconds = 1,
            HttpTimeoutSeconds = 5
        };

        var runner = new TelegramBotRunner(updateSource, notifier, repository, traceLogger, settings);

        await runner.RunAsync(cts.Token);

        Assert.Equal(1, repository.CreatePendingCalls);
        Assert.Single(notifier.Messages);
        Assert.Contains("RequestId", notifier.Messages[0].Message.Text, StringComparison.Ordinal);
        Assert.Equal(ParseMode.None, notifier.Messages[0].Message.ParseMode);

        var saved = repository.LastSaved!;
        Assert.Equal(1001, saved.TelegramUserId);
        Assert.Equal(2001, saved.TelegramChatId);
        Assert.Equal("https://youtu.be/dQw4w9WgXcQ", saved.VideoUrl);
        Assert.Equal("dQw4w9WgXcQ", saved.VideoId);
        Assert.False(string.IsNullOrWhiteSpace(saved.TraceId));
        Assert.Contains(traceLogger.Entries, x => x.Message == "request_created");
    }

    [Fact]
    public async Task RunAsync_DoesNotCreateRequest_ForInvalidUrl()
    {
        using var cts = new CancellationTokenSource();

        var updateSource = new TestUpdateSource(
            [new TelegramInboundMessage(1, 2001, 1001, "not-a-youtube-url")],
            cts);
        var notifier = new TestNotifier();
        var repository = new TestRepository();
        var traceLogger = new TestTraceLogger();
        var settings = new AppSettings
        {
            TelegramBotToken = "token",
            PostgresConnectionString = "Host=localhost;Database=test",
            PollTimeoutSeconds = 1,
            PollErrorDelaySeconds = 1,
            HttpTimeoutSeconds = 5
        };

        var runner = new TelegramBotRunner(updateSource, notifier, repository, traceLogger, settings);

        await runner.RunAsync(cts.Token);

        Assert.Equal(0, repository.CreatePendingCalls);
        Assert.Single(notifier.Messages);
        Assert.Contains("корректную ссылку", notifier.Messages[0].Message.Text, StringComparison.Ordinal);
        Assert.Equal(ParseMode.None, notifier.Messages[0].Message.ParseMode);
        Assert.Contains(traceLogger.Entries, x => x.Message == "invalid_youtube_url");
    }

    private sealed class TestUpdateSource : ITelegramUpdateSource
    {
        private readonly IReadOnlyList<TelegramInboundMessage> _messages;
        private readonly CancellationTokenSource _cancellation;
        private bool _sent;

        public TestUpdateSource(IReadOnlyList<TelegramInboundMessage> messages, CancellationTokenSource cancellation)
        {
            _messages = messages;
            _cancellation = cancellation;
        }

        public Task<IReadOnlyList<TelegramInboundMessage>> GetMessagesAsync(long? offset, int timeoutSeconds, CancellationToken cancellationToken)
        {
            if (!_sent)
            {
                _sent = true;
                _cancellation.Cancel();
                return Task.FromResult(_messages);
            }

            return Task.FromResult<IReadOnlyList<TelegramInboundMessage>>([]);
        }
    }

    private sealed class TestNotifier : ITelegramNotifier
    {
        public List<(long ChatId, TelegramOutgoingMessage Message)> Messages { get; } = [];

        public Task SendMessageAsync(long chatId, TelegramOutgoingMessage message, CancellationToken cancellationToken)
        {
            Messages.Add((chatId, message));
            return Task.CompletedTask;
        }
    }

    private sealed class TestRepository : IRequestRepository
    {
        public int CreatePendingCalls { get; private set; }
        public SavedRequest? LastSaved { get; private set; }

        public Task<Guid> CreatePendingRequestAsync(long telegramUserId, long telegramChatId, string videoUrl, string videoId, string traceId, CancellationToken cancellationToken)
        {
            CreatePendingCalls++;
            LastSaved = new SavedRequest(telegramUserId, telegramChatId, videoUrl, videoId, traceId);
            return Task.FromResult(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
        }

        public Task<SummaryRequestWorkItem?> TryAcquireNextRequestAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult<SummaryRequestWorkItem?>(null);
        }

        public Task SaveGeneratedSummaryAsync(Guid requestId, string traceId, SummaryContentData content, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task<SummaryContentData?> GetSummaryContentAsync(Guid requestId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task<SummaryRequestFailureInfo?> GetFailureInfoAsync(Guid requestId, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task MarkCompletedAsync(Guid requestId, string traceId, int deliveredMessageCount, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task MarkWaitingModelAsync(Guid requestId, string traceId, int retryCount, DateTime nextRetryAt, string lastModelError, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task ScheduleRetryAsync(Guid requestId, string traceId, string errorCode, string errorMessage, int retryCount, DateTime nextRetryAt, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public Task MarkFailedAsync(Guid requestId, string traceId, string errorCode, string errorMessage, int retryCount, string? lastModelError, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }
    }

    private sealed record SavedRequest(long TelegramUserId, long TelegramChatId, string VideoUrl, string VideoId, string TraceId);

    private sealed class TestTraceLogger : ITraceLogger
    {
        public List<TraceEntry> Entries { get; } = [];

        public Task InfoAsync(
            string component,
            string message,
            string? traceId = null,
            Guid? requestId = null,
            object? details = null,
            CancellationToken cancellationToken = default)
        {
            Entries.Add(new TraceEntry("INFO", component, message, traceId, requestId));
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
            Entries.Add(new TraceEntry("ERROR", component, message, traceId, requestId));
            return Task.CompletedTask;
        }
    }

    private sealed record TraceEntry(string Level, string Component, string Message, string? TraceId, Guid? RequestId);
}
