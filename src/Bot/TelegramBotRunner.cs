using System.Net;
using Bot.Logging;
using Bot.Persistence;
using Bot.Subtitles;
using Bot.Telegram;

namespace Bot;

public sealed class TelegramBotRunner
{
    private const string Component = "bot.telegram_runner";

    private readonly ITelegramUpdateSource _updateSource;
    private readonly ITelegramNotifier _notifier;
    private readonly IRequestRepository _repository;
    private readonly ITraceLogger _traceLogger;
    private readonly AppSettings _settings;
    private readonly IYoutubeVideoMetadataProvider _metadataProvider;

    public TelegramBotRunner(
        ITelegramUpdateSource updateSource,
        ITelegramNotifier notifier,
        IRequestRepository repository,
        ITraceLogger traceLogger,
        AppSettings settings,
        IYoutubeVideoMetadataProvider metadataProvider)
    {
        _updateSource = updateSource;
        _notifier = notifier;
        _repository = repository;
        _traceLogger = traceLogger;
        _settings = settings;
        _metadataProvider = metadataProvider;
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
                await _traceLogger.ErrorAsync(
                    component: Component,
                    message: "polling_error",
                    exception: ex,
                    details: new { offset },
                    cancellationToken: cancellationToken);
                await Task.Delay(TimeSpan.FromSeconds(_settings.PollErrorDelaySeconds), cancellationToken);
            }
        }
    }

    private async Task HandleMessageAsync(TelegramInboundMessage message, CancellationToken cancellationToken)
    {
        var traceId = Guid.NewGuid().ToString("N");
        var text = message.Text?.Trim();

        await _traceLogger.InfoAsync(
            component: Component,
            message: "message_received",
            traceId: traceId,
            details: new
            {
                telegramUserId = message.FromUserId,
                chatId = message.ChatId,
                text
            },
            cancellationToken: cancellationToken);

        if (string.IsNullOrWhiteSpace(text) || !YoutubeUrlParser.TryExtractVideoId(text, out var videoId))
        {
            await _notifier.SendMessageAsync(
                message.ChatId,
                TelegramOutgoingMessage.PlainText("Пожалуйста, пришлите корректную ссылку на YouTube-видео."),
                cancellationToken);

            await _traceLogger.InfoAsync(
                component: Component,
                message: "invalid_youtube_url",
                traceId: traceId,
                details: new
                {
                    telegramUserId = message.FromUserId,
                    rawText = text
                },
                cancellationToken: cancellationToken);
            return;
        }

        var telegramUserId = message.FromUserId ?? message.ChatId;
        var metadata = await _metadataProvider.GetAsync(videoId, cancellationToken);
        var registration = await _repository.CreatePendingRequestAsync(
            telegramUserId,
            message.ChatId,
            text,
            videoId,
            traceId,
            cancellationToken,
            metadata.VideoTitle,
            metadata.ChannelTitle,
            message.PrivateChatMessageId);

        await _traceLogger.InfoAsync(
            component: Component,
            message: "request_created",
            traceId: traceId,
            requestId: registration.RequestId,
            details: new
            {
                videoId,
                telegramUserId,
                telegramChatId = message.ChatId,
                registration.QueuePosition,
                registration.EstimatedWaitMinutes,
                registration.IsModelUnavailable
            },
            cancellationToken: cancellationToken);

        var acknowledgementMessageId = await _notifier.SendMessageAsync(
            message.ChatId,
            TelegramOutgoingMessage.Html(BuildRequestAcceptedMessage(registration, videoId, metadata)),
            cancellationToken);

        if (message.PrivateChatMessageId is not null && acknowledgementMessageId > 0 &&
            await _repository.SaveAcknowledgementAndCheckCompletionAsync(
                registration.RequestId, acknowledgementMessageId, cancellationToken))
        {
            // The worker already completed delivery and took responsibility for the source message.
            await _notifier.DeleteMessagesBestEffortAsync(message.ChatId, [acknowledgementMessageId], cancellationToken);
        }
    }

    private static string BuildRequestAcceptedMessage(
        PendingRequestRegistration registration,
        string videoId,
        YoutubeVideoMetadata metadata)
    {
        var videoUrl = YoutubeUrlParser.BuildWatchUrl(videoId);
        var title = metadata.VideoTitle is { } videoTitle
            ? $"<b>{WebUtility.HtmlEncode(TelegramVideoTitle.FormatLine(videoTitle))}</b>"
            : videoUrl;
        var channelLine = metadata.ChannelTitle is { } channel
            ? $"Канал: {WebUtility.HtmlEncode(TelegramVideoTitle.FormatLine(channel))}\n"
            : string.Empty;
        var header = $"Запрос принят.\n{title}\n{channelLine}\n";
        var queueDescription = registration.QueuePosition == 1
            ? "первый"
            : $"#{registration.QueuePosition}";

        if (registration.IsModelUnavailable)
        {
            return header +
                $"Модель сейчас недоступна. Вы {queueDescription} в очереди. " +
                $"Базовое ожидание: {registration.EstimatedWaitMinutes} минут, фактическое время может быть больше.";
        }

        return header + $"Вы {queueDescription} в очереди. " +
            $"Примерное время ожидания: {registration.EstimatedWaitMinutes} минут.";
    }
}
