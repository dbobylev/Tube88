using Microsoft.Extensions.Logging;
using Telegram.Bot.Types.Enums;

namespace Bot.Telegram;

public sealed class TelegramBotGateway : ITelegramUpdateSource, ITelegramNotifier
{
    private readonly ITelegramSdkClient _sdkClient;
    private readonly ILogger<TelegramBotGateway> _logger;

    public TelegramBotGateway(ITelegramSdkClient sdkClient, ILogger<TelegramBotGateway> logger)
    {
        _sdkClient = sdkClient;
        _logger = logger;
    }

    public async Task<IReadOnlyList<TelegramInboundMessage>> GetMessagesAsync(
        long? offset,
        int timeoutSeconds,
        CancellationToken cancellationToken)
    {
        var updates = await _sdkClient.GetUpdatesAsync(offset, timeoutSeconds, cancellationToken);

        return updates
            .Where(update => update.Message is not null)
            .Select(update => new TelegramInboundMessage(
                update.Id,
                update.Message!.Chat.Id,
                update.Message.From?.Id,
                update.Message.Text,
                update.Message.Chat.Type == ChatType.Private && update.Message.Id > 0
                    ? update.Message.Id
                    : null))
            .ToArray();
    }

    public Task<int> SendMessageAsync(long chatId, TelegramOutgoingMessage message, CancellationToken cancellationToken)
    {
        return _sdkClient.SendMessageAsync(chatId, message, cancellationToken);
    }

    public async Task DeleteMessagesBestEffortAsync(
        long chatId, IReadOnlyList<int> messageIds, CancellationToken cancellationToken)
    {
        foreach (var messageId in messageIds)
        {
            try
            {
                await _sdkClient.DeleteMessageAsync(chatId, messageId, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Could not delete Telegram message {MessageId} in chat {ChatId}",
                    messageId, chatId);
            }
        }
    }
}
