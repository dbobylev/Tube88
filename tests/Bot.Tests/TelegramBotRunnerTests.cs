using Bot.Persistence;
using Bot.Telegram;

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
        var settings = new AppSettings
        {
            TelegramBotToken = "token",
            PostgresConnectionString = "Host=localhost;Database=test",
            PollTimeoutSeconds = 1,
            PollErrorDelaySeconds = 1,
            HttpTimeoutSeconds = 5
        };

        var runner = new TelegramBotRunner(updateSource, notifier, repository, settings);

        await runner.RunAsync(cts.Token);

        Assert.Equal(1, repository.CreatePendingCalls);
        Assert.Single(notifier.Messages);
        Assert.Contains("RequestId", notifier.Messages[0].Text, StringComparison.Ordinal);

        var saved = repository.LastSaved!;
        Assert.Equal(1001, saved.TelegramUserId);
        Assert.Equal("https://youtu.be/dQw4w9WgXcQ", saved.VideoUrl);
        Assert.Equal("dQw4w9WgXcQ", saved.VideoId);
        Assert.False(string.IsNullOrWhiteSpace(saved.TraceId));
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
        var settings = new AppSettings
        {
            TelegramBotToken = "token",
            PostgresConnectionString = "Host=localhost;Database=test",
            PollTimeoutSeconds = 1,
            PollErrorDelaySeconds = 1,
            HttpTimeoutSeconds = 5
        };

        var runner = new TelegramBotRunner(updateSource, notifier, repository, settings);

        await runner.RunAsync(cts.Token);

        Assert.Equal(0, repository.CreatePendingCalls);
        Assert.Single(notifier.Messages);
        Assert.Contains("корректную ссылку", notifier.Messages[0].Text, StringComparison.Ordinal);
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
        public List<(long ChatId, string Text)> Messages { get; } = [];

        public Task SendMessageAsync(long chatId, string text, CancellationToken cancellationToken)
        {
            Messages.Add((chatId, text));
            return Task.CompletedTask;
        }
    }

    private sealed class TestRepository : IRequestRepository
    {
        public int CreatePendingCalls { get; private set; }
        public SavedRequest? LastSaved { get; private set; }

        public Task<Guid> CreatePendingRequestAsync(long telegramUserId, string videoUrl, string videoId, string traceId, CancellationToken cancellationToken)
        {
            CreatePendingCalls++;
            LastSaved = new SavedRequest(telegramUserId, videoUrl, videoId, traceId);
            return Task.FromResult(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
        }
    }

    private sealed record SavedRequest(long TelegramUserId, string VideoUrl, string VideoId, string TraceId);
}
