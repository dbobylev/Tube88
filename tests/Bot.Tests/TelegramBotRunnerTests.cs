using Bot.Persistence;
using Bot.Subtitles;
using Bot.Telegram;
using Bot.Logging;
using Telegram.Bot.Types.Enums;

namespace Bot.Tests;

public sealed class TelegramBotRunnerTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RunAsync_DeletesAcknowledgementOnlyIfDeliveryAlreadyCompleted(bool completed)
    {
        using var cts = new CancellationTokenSource();
        var updateSource = new TestUpdateSource(
            [new TelegramInboundMessage(1, 2001, 1001, "https://youtu.be/dQw4w9WgXcQ", PrivateChatMessageId: 23)], cts);
        var notifier = new TestNotifier();
        var repository = new TestRepository { CompletedWhenSavingAcknowledgement = completed };
        var runner = new TelegramBotRunner(updateSource, notifier, repository, new TestTraceLogger(),
            new AppSettings { TelegramBotToken = "token", PostgresConnectionString = "Host=localhost;Database=test" },
            new TestMetadataProvider(new(null, null)));

        await runner.RunAsync(cts.Token);

        Assert.Equal(23, repository.LastSaved!.SourceMessageId);
        Assert.Equal((repository.RegistrationToReturn.RequestId, 25), repository.Acknowledgement);
        Assert.Equal(completed ? [(2001L, 25)] : [], notifier.Deleted);
    }

    [Fact]
    public async Task RunAsync_SendsQueueConfirmation_WhenQueueIsEmpty()
    {
        using var cts = new CancellationTokenSource();

        var updateSource = new TestUpdateSource(
            [new TelegramInboundMessage(1, 2001, 1001, "https://youtu.be/dQw4w9WgXcQ")],
            cts);
        var notifier = new TestNotifier();
        var repository = new TestRepository
        {
            RegistrationToReturn = new PendingRequestRegistration(
                Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
                1,
                10,
                false)
        };
        var traceLogger = new TestTraceLogger();
        var settings = new AppSettings
        {
            TelegramBotToken = "token",
            PostgresConnectionString = "Host=localhost;Database=test",
            PollTimeoutSeconds = 1,
            PollErrorDelaySeconds = 1,
            HttpTimeoutSeconds = 5
        };

        var metadata = new TestMetadataProvider(new("Название <ролика>", "Канал & автор"));
        var runner = new TelegramBotRunner(updateSource, notifier, repository, traceLogger, settings, metadata);

        await runner.RunAsync(cts.Token);

        Assert.Equal(1, repository.CreatePendingCalls);
        Assert.Single(notifier.Messages);
        Assert.Equal(
            "Запрос принят.\n<b>Название &lt;ролика&gt;</b>\nКанал: Канал &amp; автор\n\nВы первый в очереди. Примерное время ожидания: 10 минут.",
            notifier.Messages[0].Message.Text);
        Assert.Equal(ParseMode.Html, notifier.Messages[0].Message.ParseMode);

        var saved = repository.LastSaved!;
        Assert.Equal(1001, saved.TelegramUserId);
        Assert.Equal(2001, saved.TelegramChatId);
        Assert.Equal("https://youtu.be/dQw4w9WgXcQ", saved.VideoUrl);
        Assert.Equal("dQw4w9WgXcQ", saved.VideoId);
        Assert.Equal("Название <ролика>", saved.VideoTitle);
        Assert.Equal("Канал & автор", saved.ChannelTitle);
        Assert.Equal("dQw4w9WgXcQ", Assert.Single(metadata.VideoIds));
        Assert.False(string.IsNullOrWhiteSpace(saved.TraceId));
        Assert.Contains(traceLogger.Entries, x => x.Message == "request_created");
    }

    [Fact]
    public async Task RunAsync_SendsQueueConfirmation_WhenActiveRequestsExist()
    {
        using var cts = new CancellationTokenSource();

        var updateSource = new TestUpdateSource(
            [new TelegramInboundMessage(1, 2001, 1001, "https://youtu.be/dQw4w9WgXcQ")],
            cts);
        var notifier = new TestNotifier();
        var repository = new TestRepository
        {
            RegistrationToReturn = new PendingRequestRegistration(
                Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
                3,
                30,
                false)
        };
        var traceLogger = new TestTraceLogger();
        var settings = new AppSettings
        {
            TelegramBotToken = "token",
            PostgresConnectionString = "Host=localhost;Database=test",
            PollTimeoutSeconds = 1,
            PollErrorDelaySeconds = 1,
            HttpTimeoutSeconds = 5
        };

        var runner = new TelegramBotRunner(updateSource, notifier, repository, traceLogger, settings,
            new TestMetadataProvider(new(null, null)));

        await runner.RunAsync(cts.Token);

        Assert.Single(notifier.Messages);
        Assert.Equal(
            "Запрос принят.\nhttps://www.youtube.com/watch?v=dQw4w9WgXcQ\n\nВы #3 в очереди. Примерное время ожидания: 30 минут.",
            notifier.Messages[0].Message.Text);
        Assert.Equal(ParseMode.Html, notifier.Messages[0].Message.ParseMode);
    }

    [Fact]
    public async Task RunAsync_SendsDelayedConfirmation_WhenModelIsUnavailable()
    {
        using var cts = new CancellationTokenSource();

        var updateSource = new TestUpdateSource(
            [new TelegramInboundMessage(1, 2001, 1001, "https://youtu.be/dQw4w9WgXcQ")],
            cts);
        var notifier = new TestNotifier();
        var repository = new TestRepository
        {
            RegistrationToReturn = new PendingRequestRegistration(
                Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"),
                4,
                40,
                true)
        };
        var traceLogger = new TestTraceLogger();
        var settings = new AppSettings
        {
            TelegramBotToken = "token",
            PostgresConnectionString = "Host=localhost;Database=test",
            PollTimeoutSeconds = 1,
            PollErrorDelaySeconds = 1,
            HttpTimeoutSeconds = 5
        };

        var runner = new TelegramBotRunner(updateSource, notifier, repository, traceLogger, settings,
            new TestMetadataProvider(new(null, "Канал\nс переносом")));

        await runner.RunAsync(cts.Token);

        Assert.Single(notifier.Messages);
        Assert.Equal(
            "Запрос принят.\nhttps://www.youtube.com/watch?v=dQw4w9WgXcQ\nКанал: Канал с переносом\n\nМодель сейчас недоступна. Вы #4 в очереди. Базовое ожидание: 40 минут, фактическое время может быть больше.",
            notifier.Messages[0].Message.Text);
        Assert.Equal(ParseMode.Html, notifier.Messages[0].Message.ParseMode);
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

        var metadata = new TestMetadataProvider(new(null, null));
        var runner = new TelegramBotRunner(updateSource, notifier, repository, traceLogger, settings, metadata);

        await runner.RunAsync(cts.Token);

        Assert.Equal(0, repository.CreatePendingCalls);
        Assert.Empty(metadata.VideoIds);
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
                return Task.FromResult(_messages);
            }

            _cancellation.Cancel();
            return Task.FromResult<IReadOnlyList<TelegramInboundMessage>>([]);
        }
    }

    private sealed class TestNotifier : ITelegramNotifier
    {
        public List<(long ChatId, TelegramOutgoingMessage Message)> Messages { get; } = [];

        public List<(long ChatId, int MessageId)> Deleted { get; } = [];

        public Task<int> SendMessageAsync(long chatId, TelegramOutgoingMessage message, CancellationToken cancellationToken)
        {
            Messages.Add((chatId, message));
            return Task.FromResult(25);
        }

        public Task DeleteMessagesBestEffortAsync(long chatId, IReadOnlyList<int> messageIds, CancellationToken cancellationToken)
        {
            Deleted.AddRange(messageIds.Select(id => (chatId, id)));
            return Task.CompletedTask;
        }
    }

    private sealed class TestRepository : IRequestRepository
    {
        public int CreatePendingCalls { get; private set; }
        public SavedRequest? LastSaved { get; private set; }
        public bool CompletedWhenSavingAcknowledgement { get; init; }
        public (Guid RequestId, int MessageId)? Acknowledgement { get; private set; }
        public PendingRequestRegistration RegistrationToReturn { get; set; } =
            new(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"), 1, 10, false);

        public Task<PendingRequestRegistration> CreatePendingRequestAsync(
            long telegramUserId, long telegramChatId, string videoUrl, string videoId, string traceId,
            CancellationToken cancellationToken, string? videoTitle = null, string? channelTitle = null,
            int? telegramSourceMessageId = null)
        {
            CreatePendingCalls++;
            LastSaved = new SavedRequest(telegramUserId, telegramChatId, videoUrl, videoId, traceId,
                videoTitle, channelTitle, telegramSourceMessageId);
            return Task.FromResult(RegistrationToReturn);
        }

        public Task<bool> SaveAcknowledgementAndCheckCompletionAsync(
            Guid requestId, int messageId, CancellationToken cancellationToken)
        {
            Acknowledgement = (requestId, messageId);
            return Task.FromResult(CompletedWhenSavingAcknowledgement);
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

        public Task<int[]> MarkCompletedAsync(Guid requestId, string traceId, int deliveredMessageCount, CancellationToken cancellationToken)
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

    private sealed record SavedRequest(
        long TelegramUserId, long TelegramChatId, string VideoUrl, string VideoId, string TraceId,
        string? VideoTitle, string? ChannelTitle, int? SourceMessageId);

    private sealed class TestMetadataProvider(YoutubeVideoMetadata metadata) : IYoutubeVideoMetadataProvider
    {
        public List<string> VideoIds { get; } = [];

        public Task<YoutubeVideoMetadata> GetAsync(string videoId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            VideoIds.Add(videoId);
            return Task.FromResult(metadata);
        }
    }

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
