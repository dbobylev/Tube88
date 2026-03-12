using Bot.Telegram;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace Bot.Tests;

public sealed class TelegramBotGatewayTests
{
    [Fact]
    public async Task GetMessagesAsync_MapsMessageUpdates_AndSkipsNonMessageUpdates()
    {
        var sdk = new FakeSdkClient
        {
            Updates =
            [
                new Update
                {
                    Id = 11,
                    Message = new Message
                    {
                        Chat = new Chat { Id = 5001 },
                        From = new User { Id = 7001 },
                        Text = "https://youtu.be/dQw4w9WgXcQ"
                    }
                },
                new Update { Id = 12 }
            ]
        };

        var gateway = new TelegramBotGateway(sdk);

        var messages = await gateway.GetMessagesAsync(offset: 100, timeoutSeconds: 30, CancellationToken.None);

        Assert.Single(messages);
        Assert.Equal(11, messages[0].UpdateId);
        Assert.Equal(5001, messages[0].ChatId);
        Assert.Equal(7001, messages[0].FromUserId);
        Assert.Equal("https://youtu.be/dQw4w9WgXcQ", messages[0].Text);

        Assert.Equal(100, sdk.LastOffset);
        Assert.Equal(30, sdk.LastTimeoutSeconds);
    }

    [Fact]
    public async Task SendMessageAsync_ForwardsCallToSdkClient()
    {
        var sdk = new FakeSdkClient();
        var gateway = new TelegramBotGateway(sdk);
        var message = TelegramOutgoingMessage.MarkdownV2("*hello*");

        await gateway.SendMessageAsync(5001, message, CancellationToken.None);

        Assert.Equal(5001, sdk.LastSentChatId);
        Assert.Equal("*hello*", sdk.LastSentMessage?.Text);
        Assert.Equal(ParseMode.MarkdownV2, sdk.LastSentMessage?.ParseMode);
    }

    private sealed class FakeSdkClient : ITelegramSdkClient
    {
        public IReadOnlyList<Update> Updates { get; set; } = [];
        public long? LastOffset { get; private set; }
        public int LastTimeoutSeconds { get; private set; }
        public long LastSentChatId { get; private set; }
        public TelegramOutgoingMessage? LastSentMessage { get; private set; }

        public Task<IReadOnlyList<Update>> GetUpdatesAsync(long? offset, int timeoutSeconds, CancellationToken cancellationToken)
        {
            LastOffset = offset;
            LastTimeoutSeconds = timeoutSeconds;
            return Task.FromResult(Updates);
        }

        public Task SendMessageAsync(long chatId, TelegramOutgoingMessage message, CancellationToken cancellationToken)
        {
            LastSentChatId = chatId;
            LastSentMessage = message;
            return Task.CompletedTask;
        }
    }
}
