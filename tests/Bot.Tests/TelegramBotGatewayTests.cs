using Bot.Telegram;
using Microsoft.Extensions.Logging.Abstractions;
using Telegram.Bot.Exceptions;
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
                        Id = 23,
                        Chat = new Chat { Id = 5001, Type = ChatType.Private },
                        From = new User { Id = 7001 },
                        Text = "https://youtu.be/dQw4w9WgXcQ"
                    }
                },
                new Update
                {
                    Id = 13,
                    Message = new Message { Id = 24, Chat = new Chat { Id = -5001, Type = ChatType.Group } }
                },
                new Update { Id = 12 }
            ]
        };

        var gateway = new TelegramBotGateway(sdk, NullLogger<TelegramBotGateway>.Instance);

        var messages = await gateway.GetMessagesAsync(offset: 100, timeoutSeconds: 30, CancellationToken.None);

        Assert.Equal(2, messages.Count);
        Assert.Equal(11, messages[0].UpdateId);
        Assert.Equal(5001, messages[0].ChatId);
        Assert.Equal(7001, messages[0].FromUserId);
        Assert.Equal("https://youtu.be/dQw4w9WgXcQ", messages[0].Text);
        Assert.Equal(23, messages[0].PrivateChatMessageId);
        Assert.Null(messages[1].PrivateChatMessageId);

        Assert.Equal(100, sdk.LastOffset);
        Assert.Equal(30, sdk.LastTimeoutSeconds);
    }

    [Fact]
    public async Task SendMessageAsync_ForwardsCallToSdkClient()
    {
        var sdk = new FakeSdkClient();
        var gateway = new TelegramBotGateway(sdk, NullLogger<TelegramBotGateway>.Instance);
        var message = TelegramOutgoingMessage.MarkdownV2("*hello*");

        Assert.Equal(25, await gateway.SendMessageAsync(5001, message, CancellationToken.None));

        Assert.Equal(5001, sdk.LastSentChatId);
        Assert.Equal("*hello*", sdk.LastSentMessage?.Text);
        Assert.Equal(ParseMode.MarkdownV2, sdk.LastSentMessage?.ParseMode);
    }

    [Fact]
    public async Task DeleteMessagesBestEffortAsync_ContinuesWhenTheSourceMessageCannotBeDeleted()
    {
        var sdk = new FakeSdkClient();
        var gateway = new TelegramBotGateway(sdk, NullLogger<TelegramBotGateway>.Instance);

        await gateway.DeleteMessagesBestEffortAsync(5001, [23, 25], CancellationToken.None);

        Assert.Equal([(5001L, 23), (5001L, 25)], sdk.DeleteAttempts);
    }

    private sealed class FakeSdkClient : ITelegramSdkClient
    {
        public IReadOnlyList<Update> Updates { get; set; } = [];
        public long? LastOffset { get; private set; }
        public int LastTimeoutSeconds { get; private set; }
        public long LastSentChatId { get; private set; }
        public TelegramOutgoingMessage? LastSentMessage { get; private set; }
        public List<(long ChatId, int MessageId)> DeleteAttempts { get; } = [];

        public Task<IReadOnlyList<Update>> GetUpdatesAsync(long? offset, int timeoutSeconds, CancellationToken cancellationToken)
        {
            LastOffset = offset;
            LastTimeoutSeconds = timeoutSeconds;
            return Task.FromResult(Updates);
        }

        public Task<int> SendMessageAsync(long chatId, TelegramOutgoingMessage message, CancellationToken cancellationToken)
        {
            LastSentChatId = chatId;
            LastSentMessage = message;
            return Task.FromResult(25);
        }

        public Task DeleteMessageAsync(long chatId, int messageId, CancellationToken cancellationToken)
        {
            DeleteAttempts.Add((chatId, messageId));
            return messageId == 23
                ? Task.FromException(new ApiRequestException("message can't be deleted", 400))
                : Task.CompletedTask;
        }
    }
}
