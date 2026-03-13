using Bot.Logging;
using Bot.Persistence;
using Bot.Subtitles;
using Bot.Summary;
using Bot.Telegram;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bot.Worker;

public class SummaryWorker : BackgroundService
{
    private const string Component = "worker.summary_pipeline";
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan DefaultMaxModelUnavailableWait = TimeSpan.FromDays(3);

    private readonly IRequestRepository _requestRepository;
    private readonly ISubtitleProvider _subtitleProvider;
    private readonly IAiSummaryProvider _aiSummaryProvider;
    private readonly ITelegramNotifier _telegramNotifier;
    private readonly ITelegramSummaryMessageBuilder _telegramMessageBuilder;
    private readonly ITraceLogger _traceLogger;
    private readonly ISystemClock _clock;
    private readonly IOptions<WorkerOptions> _options;

    public SummaryWorker(
        IRequestRepository requestRepository,
        ISubtitleProvider subtitleProvider,
        IAiSummaryProvider aiSummaryProvider,
        ITelegramNotifier telegramNotifier,
        ITelegramSummaryMessageBuilder telegramMessageBuilder,
        ITraceLogger traceLogger,
        ISystemClock clock,
        IOptions<WorkerOptions> options)
    {
        _requestRepository = requestRepository;
        _subtitleProvider = subtitleProvider;
        _aiSummaryProvider = aiSummaryProvider;
        _telegramNotifier = telegramNotifier;
        _telegramMessageBuilder = telegramMessageBuilder;
        _traceLogger = traceLogger;
        _clock = clock;
        _options = options;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var normalized = Normalize(_options.Value);
        var serviceTraceId = Guid.NewGuid().ToString("N");

        await _traceLogger.InfoAsync(
            component: Component,
            message: "worker_started",
            traceId: serviceTraceId,
            details: new
            {
                normalized.PollIntervalMs,
                normalized.BatchSize,
                normalized.MaxRetryCount,
                normalized.RetryBaseDelayMs,
                normalized.MaxModelUnavailableWaitMs
            },
            cancellationToken: stoppingToken);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var processed = 0;

                try
                {
                    for (var index = 0; index < normalized.BatchSize; index++)
                    {
                        var request = await _requestRepository.TryAcquireNextRequestAsync(stoppingToken);
                        if (request is null)
                        {
                            break;
                        }

                        processed++;
                        await ProcessRequestAsync(request, normalized, stoppingToken);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    await _traceLogger.ErrorAsync(
                        component: Component,
                        message: "worker_iteration_failed",
                        exception: ex,
                        traceId: serviceTraceId,
                        cancellationToken: stoppingToken);
                }

                if (processed >= normalized.BatchSize)
                {
                    continue;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(normalized.PollIntervalMs), stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            await _traceLogger.InfoAsync(
                component: Component,
                message: "worker_stopped",
                traceId: serviceTraceId,
                cancellationToken: CancellationToken.None);
        }
    }

    private async Task ProcessRequestAsync(
        SummaryRequestWorkItem request,
        WorkerOptions options,
        CancellationToken cancellationToken)
    {
        await _traceLogger.InfoAsync(
            component: Component,
            message: "request_processing_started",
            traceId: request.TraceId,
            requestId: request.Id,
            details: new
            {
                request.VideoId,
                request.PreviousStatus,
                request.RetryCount
            },
            cancellationToken: cancellationToken);

        try
        {
            var content = await _requestRepository.GetSummaryContentAsync(request.Id, cancellationToken);
            if (content is null)
            {
                content = await GenerateSummaryAsync(request, cancellationToken);
            }
            else
            {
                await _traceLogger.InfoAsync(
                    component: Component,
                    message: "summary_reused_for_delivery",
                    traceId: request.TraceId,
                    requestId: request.Id,
                    details: new
                    {
                        request.VideoId,
                        request.TelegramChatId,
                        summaryLength = content.SummaryText.Length
                    },
                    cancellationToken: cancellationToken);
            }

            await DeliverSummaryAsync(request, content, options, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (SubtitleProviderException ex)
        {
            await HandleSubtitleExceptionAsync(request, ex, options, cancellationToken);
        }
        catch (AiSummaryProviderException ex) when (ex.Code == AiSummaryErrorCode.ModelUnavailable)
        {
            await HandleModelUnavailableAsync(request, ex, options, cancellationToken);
        }
        catch (AiSummaryProviderException ex)
        {
            await HandleSummaryExceptionAsync(request, ex, options, cancellationToken);
        }
        catch (Exception ex)
        {
            await _requestRepository.MarkFailedAsync(
                request.Id,
                request.TraceId,
                errorCode: "worker.unexpected_error",
                errorMessage: LimitErrorMessage(ex.Message),
                retryCount: request.RetryCount,
                lastModelError: null,
                cancellationToken: cancellationToken);

            await _traceLogger.ErrorAsync(
                component: Component,
                message: "request_failed",
                exception: ex,
                traceId: request.TraceId,
                requestId: request.Id,
                details: new { errorCode = "worker.unexpected_error", stage = "worker" },
                cancellationToken: cancellationToken);
        }
    }

    private async Task<SummaryContentData> GenerateSummaryAsync(
        SummaryRequestWorkItem request,
        CancellationToken cancellationToken)
    {
        await _traceLogger.InfoAsync(
            component: Component,
            message: "subtitle_fetch_started",
            traceId: request.TraceId,
            requestId: request.Id,
            details: new { request.VideoId },
            cancellationToken: cancellationToken);

        var subtitleResult = await _subtitleProvider.GetAutoSubtitlesAsync(request.VideoUrl, cancellationToken);

        await _traceLogger.InfoAsync(
            component: Component,
            message: "subtitle_fetch_completed",
            traceId: request.TraceId,
            requestId: request.Id,
            details: new
            {
                subtitleResult.Language,
                subtitleResult.Source,
                subtitleLength = subtitleResult.Text.Length
            },
            cancellationToken: cancellationToken);

        await _traceLogger.InfoAsync(
            component: Component,
            message: "summary_generation_started",
            traceId: request.TraceId,
            requestId: request.Id,
            details: new
            {
                subtitleResult.Language,
                subtitleLength = subtitleResult.Text.Length
            },
            cancellationToken: cancellationToken);

        var summaryResult = await _aiSummaryProvider.GenerateSummaryAsync(
            subtitleResult.Text,
            subtitleResult.Language,
            cancellationToken);

        await _traceLogger.InfoAsync(
            component: Component,
            message: "summary_generation_completed",
            traceId: request.TraceId,
            requestId: request.Id,
            details: new
            {
                summaryResult.Model,
                summaryResult.Provider,
                summaryResult.PromptVersion,
                summaryLength = summaryResult.SummaryText.Length
            },
            cancellationToken: cancellationToken);

        var content = new SummaryContentData(
            subtitleResult.Text,
            summaryResult.SummaryText,
            subtitleResult.Language,
            subtitleResult.Source);

        await _requestRepository.SaveGeneratedSummaryAsync(
            request.Id,
            request.TraceId,
            content,
            cancellationToken);

        return content;
    }

    private async Task DeliverSummaryAsync(
        SummaryRequestWorkItem request,
        SummaryContentData content,
        WorkerOptions options,
        CancellationToken cancellationToken)
    {
        try
        {
            var messages = await _telegramMessageBuilder.BuildMessagesAsync(
                request.Id,
                content.SummaryText,
                cancellationToken);

            await _traceLogger.InfoAsync(
                component: Component,
                message: "delivery_started",
                traceId: request.TraceId,
                requestId: request.Id,
                details: new
                {
                    request.VideoId,
                    request.TelegramChatId,
                    messageCount = messages.Count
                },
                cancellationToken: cancellationToken);

            foreach (var message in messages)
            {
                await _telegramNotifier.SendMessageAsync(request.TelegramChatId, message, cancellationToken);
            }

            await _requestRepository.MarkCompletedAsync(
                request.Id,
                request.TraceId,
                messages.Count,
                cancellationToken);

            await _traceLogger.InfoAsync(
                component: Component,
                message: "delivery_succeeded",
                traceId: request.TraceId,
                requestId: request.Id,
                details: new
                {
                    request.VideoId,
                    request.TelegramChatId,
                    messageCount = messages.Count
                },
                cancellationToken: cancellationToken);

            await _traceLogger.InfoAsync(
                component: Component,
                message: "request_completed",
                traceId: request.TraceId,
                requestId: request.Id,
                details: new
                {
                    content.Language,
                    content.SubtitleSource,
                    request.TelegramChatId,
                    messageCount = messages.Count
                },
                cancellationToken: cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            await HandleDeliveryExceptionAsync(request, ex, options, cancellationToken);
        }
    }

    private async Task HandleSubtitleExceptionAsync(
        SummaryRequestWorkItem request,
        SubtitleProviderException exception,
        WorkerOptions options,
        CancellationToken cancellationToken)
    {
        if (exception.Code == SubtitleErrorCode.Timeout
            && TryGetRetry(request.RetryCount, options, out var retryCount, out var nextRetryAt))
        {
            await _requestRepository.ScheduleRetryAsync(
                request.Id,
                request.TraceId,
                MapSubtitleErrorCode(exception.Code),
                LimitErrorMessage(exception.Message),
                retryCount,
                nextRetryAt,
                cancellationToken);

            await _traceLogger.ErrorAsync(
                component: Component,
                message: "request_retry_scheduled",
                exception: exception,
                traceId: request.TraceId,
                requestId: request.Id,
                details: new
                {
                    errorCode = MapSubtitleErrorCode(exception.Code),
                    retryCount,
                    nextRetryAt,
                    stage = "subtitles"
                },
                cancellationToken: cancellationToken);
            return;
        }

        await _requestRepository.MarkFailedAsync(
            request.Id,
            request.TraceId,
            MapSubtitleErrorCode(exception.Code),
            LimitErrorMessage(exception.Message),
            retryCount: request.RetryCount,
            lastModelError: null,
            cancellationToken: cancellationToken);

        await _traceLogger.ErrorAsync(
            component: Component,
            message: "request_failed",
            exception: exception,
            traceId: request.TraceId,
            requestId: request.Id,
            details: new
            {
                errorCode = MapSubtitleErrorCode(exception.Code),
                stage = "subtitles"
            },
            cancellationToken: cancellationToken);
    }

    private async Task HandleModelUnavailableAsync(
        SummaryRequestWorkItem request,
        AiSummaryProviderException exception,
        WorkerOptions options,
        CancellationToken cancellationToken)
    {
        if (!TryGetModelUnavailableRetry(
                request.RetryCount,
                options,
                out var retryCount,
                out var nextRetryAt,
                out var accumulatedWait))
        {
            var maxWait = TimeSpan.FromMilliseconds(options.MaxModelUnavailableWaitMs);
            var failureMessage = BuildModelWaitTimeoutMessage(exception.Message, maxWait);
            await _requestRepository.MarkFailedAsync(
                request.Id,
                request.TraceId,
                MapAiErrorCode(exception.Code),
                LimitErrorMessage(failureMessage),
                retryCount: request.RetryCount,
                lastModelError: LimitErrorMessage(exception.Message),
                cancellationToken: cancellationToken);

            await _traceLogger.ErrorAsync(
                component: Component,
                message: "request_failed",
                exception: exception,
                traceId: request.TraceId,
                requestId: request.Id,
                details: new
                {
                    errorCode = MapAiErrorCode(exception.Code),
                    stage = "summary",
                    reason = "model_wait_limit_exceeded",
                    retryCount = request.RetryCount,
                    maxModelUnavailableWaitMs = options.MaxModelUnavailableWaitMs
                },
                cancellationToken: cancellationToken);
            return;
        }

        var lastModelError = LimitErrorMessage(exception.Message);
        await _requestRepository.MarkWaitingModelAsync(
            request.Id,
            request.TraceId,
            retryCount,
            nextRetryAt,
            lastModelError,
            cancellationToken);

        await _traceLogger.ErrorAsync(
            component: Component,
            message: "request_waiting_model",
            exception: exception,
            traceId: request.TraceId,
            requestId: request.Id,
            details: new
            {
                retryCount,
                nextRetryAt,
                errorCode = MapAiErrorCode(exception.Code),
                accumulatedWaitMs = (long)accumulatedWait.TotalMilliseconds,
                maxModelUnavailableWaitMs = options.MaxModelUnavailableWaitMs
            },
            cancellationToken: cancellationToken);
    }

    private async Task HandleSummaryExceptionAsync(
        SummaryRequestWorkItem request,
        AiSummaryProviderException exception,
        WorkerOptions options,
        CancellationToken cancellationToken)
    {
        if (exception.Code == AiSummaryErrorCode.Timeout
            && TryGetRetry(request.RetryCount, options, out var retryCount, out var nextRetryAt))
        {
            await _requestRepository.ScheduleRetryAsync(
                request.Id,
                request.TraceId,
                MapAiErrorCode(exception.Code),
                LimitErrorMessage(exception.Message),
                retryCount,
                nextRetryAt,
                cancellationToken);

            await _traceLogger.ErrorAsync(
                component: Component,
                message: "request_retry_scheduled",
                exception: exception,
                traceId: request.TraceId,
                requestId: request.Id,
                details: new
                {
                    errorCode = MapAiErrorCode(exception.Code),
                    retryCount,
                    nextRetryAt,
                    stage = "summary"
                },
                cancellationToken: cancellationToken);
            return;
        }

        await _requestRepository.MarkFailedAsync(
            request.Id,
            request.TraceId,
            MapAiErrorCode(exception.Code),
            LimitErrorMessage(exception.Message),
            retryCount: request.RetryCount,
            lastModelError: null,
            cancellationToken: cancellationToken);

        await _traceLogger.ErrorAsync(
            component: Component,
            message: "request_failed",
            exception: exception,
            traceId: request.TraceId,
            requestId: request.Id,
            details: new
            {
                errorCode = MapAiErrorCode(exception.Code),
                stage = "summary"
            },
            cancellationToken: cancellationToken);
    }

    private async Task HandleDeliveryExceptionAsync(
        SummaryRequestWorkItem request,
        Exception exception,
        WorkerOptions options,
        CancellationToken cancellationToken)
    {
        if (TryGetRetry(request.RetryCount, options, out var retryCount, out var nextRetryAt))
        {
            await _requestRepository.ScheduleRetryAsync(
                request.Id,
                request.TraceId,
                errorCode: "delivery.telegram_send_failed",
                errorMessage: LimitErrorMessage(exception.Message),
                retryCount: retryCount,
                nextRetryAt: nextRetryAt,
                cancellationToken: cancellationToken);

            await _traceLogger.ErrorAsync(
                component: Component,
                message: "delivery_failed",
                exception: exception,
                traceId: request.TraceId,
                requestId: request.Id,
                details: new
                {
                    request.VideoId,
                    request.TelegramChatId,
                    errorCode = "delivery.telegram_send_failed",
                    retryCount,
                    nextRetryAt
                },
                cancellationToken: cancellationToken);
            return;
        }

        await _requestRepository.MarkFailedAsync(
            request.Id,
            request.TraceId,
            errorCode: "delivery.telegram_send_failed",
            errorMessage: LimitErrorMessage(exception.Message),
            retryCount: request.RetryCount,
            lastModelError: null,
            cancellationToken: cancellationToken);

        await _traceLogger.ErrorAsync(
            component: Component,
            message: "delivery_failed",
            exception: exception,
            traceId: request.TraceId,
            requestId: request.Id,
            details: new
            {
                request.VideoId,
                request.TelegramChatId,
                errorCode = "delivery.telegram_send_failed",
                retryCount = request.RetryCount
            },
            cancellationToken: cancellationToken);
    }

    private bool TryGetRetry(int currentRetryCount, WorkerOptions options, out int retryCount, out DateTime nextRetryAt)
    {
        retryCount = currentRetryCount + 1;
        if (retryCount > options.MaxRetryCount)
        {
            nextRetryAt = default;
            return false;
        }

        var retryDelay = CalculateRetryDelay(retryCount, options.RetryBaseDelayMs);
        nextRetryAt = _clock.UtcNow.Add(retryDelay);
        return true;
    }

    private bool TryGetModelUnavailableRetry(
        int currentRetryCount,
        WorkerOptions options,
        out int retryCount,
        out DateTime nextRetryAt,
        out TimeSpan accumulatedWait)
    {
        retryCount = currentRetryCount + 1;

        var maxWait = TimeSpan.FromMilliseconds(options.MaxModelUnavailableWaitMs);
        var retryDelay = CalculateRetryDelay(retryCount, options.RetryBaseDelayMs);
        accumulatedWait = CalculateAccumulatedRetryDelay(retryCount, options.RetryBaseDelayMs, maxWait);
        if (accumulatedWait > maxWait)
        {
            nextRetryAt = default;
            return false;
        }

        nextRetryAt = _clock.UtcNow.Add(retryDelay);
        return true;
    }

    private static TimeSpan CalculateRetryDelay(int retryCount, int retryBaseDelayMs)
    {
        var exponent = Math.Max(0, retryCount - 1);
        var delayMs = retryBaseDelayMs * Math.Pow(2, exponent);
        var cappedDelayMs = Math.Min(delayMs, MaxRetryDelay.TotalMilliseconds);
        return TimeSpan.FromMilliseconds(cappedDelayMs);
    }

    private static TimeSpan CalculateAccumulatedRetryDelay(
        int retryCount,
        int retryBaseDelayMs,
        TimeSpan maxWait)
    {
        var totalDelayMs = 0d;
        for (var currentRetry = 1; currentRetry <= retryCount; currentRetry++)
        {
            totalDelayMs += CalculateRetryDelay(currentRetry, retryBaseDelayMs).TotalMilliseconds;
            if (totalDelayMs > maxWait.TotalMilliseconds)
            {
                break;
            }
        }

        return TimeSpan.FromMilliseconds(totalDelayMs);
    }

    private static WorkerOptions Normalize(WorkerOptions options)
    {
        return new WorkerOptions
        {
            PollIntervalMs = options.PollIntervalMs <= 0 ? 1000 : options.PollIntervalMs,
            BatchSize = options.BatchSize <= 0 ? 1 : options.BatchSize,
            MaxRetryCount = Math.Max(0, options.MaxRetryCount),
            RetryBaseDelayMs = options.RetryBaseDelayMs <= 0 ? 30000 : options.RetryBaseDelayMs,
            MaxModelUnavailableWaitMs = options.MaxModelUnavailableWaitMs <= 0
                ? (int)DefaultMaxModelUnavailableWait.TotalMilliseconds
                : options.MaxModelUnavailableWaitMs
        };
    }

    private static string LimitErrorMessage(string message)
    {
        return message.Length <= 1000 ? message : message[..1000];
    }

    private static string BuildModelWaitTimeoutMessage(string providerMessage, TimeSpan maxWait)
    {
        return $"{providerMessage} Maximum wait time for model availability ({maxWait:c}) was exceeded.";
    }

    private static string MapAiErrorCode(AiSummaryErrorCode code)
    {
        return code switch
        {
            AiSummaryErrorCode.ModelUnavailable => "ai.model_unavailable",
            AiSummaryErrorCode.Timeout => "ai.timeout",
            AiSummaryErrorCode.InvalidResponse => "ai.invalid_response",
            _ => "ai.provider_failed"
        };
    }

    private static string MapSubtitleErrorCode(SubtitleErrorCode code)
    {
        return code switch
        {
            SubtitleErrorCode.NoSubtitles => "subtitle.no_subtitles",
            SubtitleErrorCode.VideoUnavailable => "subtitle.video_unavailable",
            SubtitleErrorCode.Timeout => "subtitle.timeout",
            _ => "subtitle.external_tool_failed"
        };
    }
}
