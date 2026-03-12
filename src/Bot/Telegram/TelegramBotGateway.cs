namespace Bot.Telegram;

public sealed class TelegramBotGateway : ITelegramUpdateSource, ITelegramNotifier
{
    private readonly ITelegramSdkClient _sdkClient;

    public TelegramBotGateway(ITelegramSdkClient sdkClient)
    {
        _sdkClient = sdkClient;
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
                update.Message.Text))
            .ToArray();
    }

    public Task SendMessageAsync(long chatId, TelegramOutgoingMessage message, CancellationToken cancellationToken)
    {
        return _sdkClient.SendMessageAsync(chatId, message, cancellationToken);
    }
}
