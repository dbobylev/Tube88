using Bot.Logging;
using Bot.Persistence;
using Bot.Telegram;

namespace Bot;

public sealed class TelegramBotRunner
{
    private readonly TelegramBotApiClient _client;
    private readonly IRequestRepository _repository;
    private readonly AppSettings _settings;

    public TelegramBotRunner(TelegramBotApiClient client, IRequestRepository repository, AppSettings settings)
    {
        _client = client;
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
                var updates = await _client.GetUpdatesAsync(offset, _settings.PollTimeoutSeconds, cancellationToken);

                foreach (var update in updates.OrderBy(u => u.UpdateId))
                {
                    offset = update.UpdateId + 1;

                    if (update.Message?.Text is null)
                    {
                        continue;
                    }

                    await HandleMessageAsync(update.Message, cancellationToken);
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

    private async Task HandleMessageAsync(TelegramMessage message, CancellationToken cancellationToken)
    {
        var traceId = Guid.NewGuid().ToString("N");
        var text = message.Text?.Trim();

        JsonLog.Info("message_received", new
        {
            traceId,
            telegramUserId = message.From?.Id,
            chatId = message.Chat.Id,
            text
        });

        if (string.IsNullOrWhiteSpace(text) || !YoutubeUrlParser.TryExtractVideoId(text, out var videoId))
        {
            await _client.SendMessageAsync(
                message.Chat.Id,
                "Пожалуйста, пришлите корректную ссылку на YouTube-видео.",
                cancellationToken);

            JsonLog.Info("invalid_youtube_url", new
            {
                traceId,
                telegramUserId = message.From?.Id,
                rawText = text
            });
            return;
        }

        var telegramUserId = message.From?.Id ?? message.Chat.Id;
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

        await _client.SendMessageAsync(
            message.Chat.Id,
            $"Задача принята. RequestId: {requestId}",
            cancellationToken);
    }
}
