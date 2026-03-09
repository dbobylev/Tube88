using Bot.Logging;
using Bot.Persistence;
using Bot.Telegram;

namespace Bot;

public sealed class TelegramBotRunner
{
    private readonly ITelegramUpdateSource _updateSource;
    private readonly ITelegramNotifier _notifier;
    private readonly IRequestRepository _repository;
    private readonly AppSettings _settings;

    public TelegramBotRunner(
        ITelegramUpdateSource updateSource,
        ITelegramNotifier notifier,
        IRequestRepository repository,
        AppSettings settings)
    {
        _updateSource = updateSource;
        _notifier = notifier;
        _repository = repository;
        _settings = settings;
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        long? offset = null;

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var updates = await _updateSource.GetMessagesAsync(offset, _settings.PollTimeoutSeconds, cancellationToken);

                foreach (var update in updates.OrderBy(u => u.UpdateId))
                {
                    offset = update.UpdateId + 1;
                    await HandleMessageAsync(update, cancellationToken);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                JsonLog.Error("polling_error", ex);
                await Task.Delay(TimeSpan.FromSeconds(_settings.PollErrorDelaySeconds), cancellationToken);
            }
        }
    }

    private async Task HandleMessageAsync(TelegramInboundMessage message, CancellationToken cancellationToken)
    {
        var traceId = Guid.NewGuid().ToString("N");
        var text = message.Text?.Trim();

        JsonLog.Info("message_received", new
        {
            traceId,
            telegramUserId = message.FromUserId,
            chatId = message.ChatId,
            text
        });

        if (string.IsNullOrWhiteSpace(text) || !YoutubeUrlParser.TryExtractVideoId(text, out var videoId))
        {
            await _notifier.SendMessageAsync(
                message.ChatId,
                "Пожалуйста, пришлите корректную ссылку на YouTube-видео.",
                cancellationToken);

            JsonLog.Info("invalid_youtube_url", new
            {
                traceId,
                telegramUserId = message.FromUserId,
                rawText = text
            });
            return;
        }

        var telegramUserId = message.FromUserId ?? message.ChatId;
        var requestId = await _repository.CreatePendingRequestAsync(
            telegramUserId,
            text,
            videoId,
            traceId,
            cancellationToken);

        JsonLog.Info("request_created", new
        {
            traceId,
            requestId,
            videoId,
            telegramUserId
        });

        await _notifier.SendMessageAsync(
            message.ChatId,
            $"Задача принята. RequestId: {requestId}",
            cancellationToken);
    }
}
