using System.Net.Http.Json;
using Telegram.Bot;
using Telegram.Bot.Requests;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace Bot.Telegram;

public sealed class TelegramBotSdkClient : ITelegramSdkClient
{
    private readonly ITelegramBotClient _client;

    public TelegramBotSdkClient(ITelegramBotClient client)
    {
        _client = client;
    }

    public async Task<IReadOnlyList<Update>> GetUpdatesAsync(long? offset, int timeoutSeconds, CancellationToken cancellationToken)
    {
        int? sdkOffset = offset.HasValue ? checked((int)offset.Value) : null;

        Update[] updates = await _client.GetUpdates(
            offset: sdkOffset,
            timeout: timeoutSeconds,
            allowedUpdates: [UpdateType.Message],
            cancellationToken: cancellationToken);

        return updates;
    }

    public async Task<int> SendMessageAsync(long chatId, TelegramOutgoingMessage message, CancellationToken cancellationToken)
    {
        var sent = message.IsRich
            ? await _client.SendRequest(new SendRichMessageRequest(chatId, message.Text), cancellationToken)
            : await _client.SendMessage(chatId, message.Text, parseMode: message.ParseMode,
                cancellationToken: cancellationToken);
        return sent.Id;
    }

    public Task DeleteMessageAsync(long chatId, int messageId, CancellationToken cancellationToken)
        => _client.DeleteMessage(chatId, messageId, cancellationToken);

    private sealed class SendRichMessageRequest(long chatId, string markdown) : RequestBase<Message>("sendRichMessage")
    {
        public override HttpContent ToHttpContent() => JsonContent.Create(new
        {
            chat_id = chatId,
            rich_message = new { markdown }
        });
    }
}
