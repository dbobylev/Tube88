using Bot.Logging;
using Bot.Persistence;
using Bot.Subtitles;
using Bot.Summary;
using Bot.Telegram;
using Bot.Worker;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types.Enums;

namespace Bot.Tests;

public sealed class SummaryWorkerTests
{
    [Theory]
    [InlineData(true, 0, "Completed", 0)]
    [InlineData(false, 0, "Completed", 2)]
    [InlineData(true, 400, "Completed", 2)]
    [InlineData(true, 404, "Completed", 2)]
    [InlineData(true, 429, "Failed", 0)]
    [InlineData(true, -1, "Failed", 0)]
    [InlineData(false, -2, "Failed", 1)]
    [InlineData(true, 0, "Completed", 0, true)]
    [InlineData(true, 400, "Completed", 2, true)]
    [InlineData(true, -1, "Failed", 0, true)]
    public async Task Worker_FallsBackOnlyForDefinitiveRichRejection(
        bool canBuildRich, int errorCode, string status, int expectedLegacyMessages, bool multipart = false)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        await EnsureCreatedAsync(options);
        var clock = new FakeClock(new DateTime(2026, 3, 10, 12, 0, 0, DateTimeKind.Utc));
        var repository = new PostgresRequestRepository(new TestDbContextFactory(options), clock);
        var request = await repository.CreatePendingRequestAsync(
            1001, 2001, "https://youtu.be/dQw4w9WgXcQ", "dQw4w9WgXcQ", "trace-rich", CancellationToken.None,
            videoTitle: "Название ролика", channelTitle: "Название канала", telegramSourceMessageId: 23);
        Assert.False(await repository.SaveAcknowledgementAndCheckCompletionAsync(request.RequestId, 25, CancellationToken.None));
        Exception? error = errorCode switch
        {
            0 => null,
            -1 => new TimeoutException(),
            -2 => null,
            400 => new ApiRequestException("Bad Request: invalid Rich Message markdown", errorCode),
            404 => new ApiRequestException("Not Found", errorCode),
            _ => new ApiRequestException("Too Many Requests", errorCode)
        };
        var notifier = new TestNotifier(richException: error)
        {
            FailSecondLegacyPart = errorCode == -2,
            RichPartToReject = multipart ? 2 : 1
        };
        var builder = new TestMessageBuilder { CanBuildRich = canBuildRich, LegacyPartCount = 2, SplitRich = multipart };
        var workerOptions = CreateWorkerOptions();
        workerOptions.MaxRetryCount = 0;
        using var worker = new SummaryWorker(repository,
            new TestSubtitleProvider(new SubtitleResult("subtitle", "en", "auto", "<xml/>")),
            new TestAiSummaryProvider(new SummaryResult(multipart ? "first\n\nsecond" : "summary", "llama3", "ollama", "v1")),
            notifier, builder, new TestTraceLogger(), clock, Options.Create(workerOptions),
            Options.Create(new TelegramFormattingOptions { SummaryDeliveryMode = SummaryDeliveryMode.Rich }));

        await worker.StartAsync(CancellationToken.None);
        try
        {
            await WaitForStatusAsync(options, request.RequestId, status);
            if (status == "Completed")
            {
                await notifier.CleanupFinished.Task.WaitAsync(TimeSpan.FromSeconds(5));
            }
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        Assert.Equal(canBuildRich ? multipart ? 2 : 1 : 0, notifier.Attempts.Count(message => message.IsRich));
        Assert.Equal(expectedLegacyMessages, notifier.Messages.Count(entry => entry.Message.ParseMode == ParseMode.MarkdownV2));
        Assert.Equal(expectedLegacyMessages == 0 ? 0 : 1, builder.Calls.Count);
        if (multipart && expectedLegacyMessages > 0)
        {
            Assert.Equal("second", Assert.Single(builder.Calls).SummaryText);
        }
        Assert.All(notifier.Attempts.Where(message => message.IsRich || message.ParseMode == ParseMode.MarkdownV2),
            message =>
            {
                Assert.Contains("Название ролика", message.Text, StringComparison.Ordinal);
                Assert.Contains("Название канала", message.Text, StringComparison.Ordinal);
                Assert.Contains("https://www.youtube.com/watch?v=dQw4w9WgXcQ", message.Text, StringComparison.Ordinal);
            });
        if (status == "Completed")
        {
            Assert.Equal([(2001L, 23), (2001L, 25)], notifier.Deleted);
            var richCount = multipart ? (errorCode == 0 ? 2 : 1) : (expectedLegacyMessages == 0 ? 1 : 0);
            Assert.Equal(richCount + expectedLegacyMessages, notifier.MessageCountAtCleanup);
        }
        else
        {
            Assert.Empty(notifier.Deleted);
        }
    }

    [Fact]
    public async Task Worker_CompletesPendingRequest_AndPersistsContentAndEvents()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await EnsureCreatedAsync(options);

        var fixedNow = new DateTime(2026, 3, 10, 12, 0, 0, DateTimeKind.Utc);
        var repository = new PostgresRequestRepository(new TestDbContextFactory(options), new FakeClock(fixedNow));
        var requestId = (await repository.CreatePendingRequestAsync(
            telegramUserId: 1001,
            telegramChatId: 2001,
            videoUrl: "https://youtu.be/dQw4w9WgXcQ",
            videoId: "dQw4w9WgXcQ",
            traceId: "trace-123",
            cancellationToken: CancellationToken.None)).RequestId;

        var traceLogger = new TestTraceLogger();
        var notifier = new TestNotifier();
        var messageBuilder = new TestMessageBuilder();
        using var worker = new SummaryWorker(
            repository,
            new TestSubtitleProvider(new SubtitleResult("subtitle text", "en", "auto", "<xml/>")),
            new TestAiSummaryProvider(new SummaryResult("summary text", "llama3", "ollama", "v1")),
            notifier,
            messageBuilder,
            traceLogger,
            new FakeClock(fixedNow),
            Options.Create(CreateWorkerOptions()));

        await worker.StartAsync(CancellationToken.None);

        try
        {
            await WaitForStatusAsync(options, requestId, "Completed");
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        await using var verifyContext = new AppDbContext(options);
        var request = await verifyContext.SummaryRequests.SingleAsync(x => x.Id == requestId);
        var content = await verifyContext.SummaryContents.SingleAsync(x => x.RequestId == requestId);
        var events = await verifyContext.RequestEvents
            .Where(x => x.RequestId == requestId)
            .Select(x => x.EventType)
            .ToListAsync();

        Assert.Equal("Completed", request.Status);
        Assert.Equal("subtitle text", content.SubtitleText);
        Assert.Equal("summary text", content.SummaryText);
        Assert.Equal("en", content.Language);
        Assert.Equal("auto", content.SubtitleSource);
        Assert.Single(messageBuilder.Calls);
        Assert.Equal("summary text", messageBuilder.Calls[0].SummaryText);
        Assert.Single(notifier.Messages);
        Assert.Equal(2001, notifier.Messages[0].ChatId);
        Assert.Equal("https://www.youtube.com/watch?v=dQw4w9WgXcQ", messageBuilder.Calls[0].VideoTitle);
        Assert.Equal(ParseMode.MarkdownV2, notifier.Messages[0].Message.ParseMode);
        Assert.Contains("WorkerPicked", events);
        Assert.Contains("SubtitlesFetched", events);
        Assert.Contains("SummaryGenerated", events);
        Assert.Contains("DeliverySucceeded", events);
        Assert.Contains(traceLogger.Entries, x => x.Message == "subtitle_fetch_started" && x.RequestId == requestId);
        Assert.Contains(traceLogger.Entries, x => x.Message == "summary_generation_completed" && x.RequestId == requestId);
        Assert.Contains(traceLogger.Entries, x => x.Message == "delivery_started" && x.RequestId == requestId);
        Assert.Contains(traceLogger.Entries, x => x.Message == "delivery_succeeded" && x.RequestId == requestId);
        Assert.Contains(traceLogger.Entries, x => x.Message == "request_completed" && x.RequestId == requestId);
    }

    [Fact]
    public async Task Worker_RetriesDeliveryFailure_AndReusesGeneratedSummary()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await EnsureCreatedAsync(options);

        var fixedNow = new DateTime(2026, 3, 10, 12, 30, 0, DateTimeKind.Utc);
        var repository = new PostgresRequestRepository(new TestDbContextFactory(options), new FakeClock(fixedNow));
        var requestId = (await repository.CreatePendingRequestAsync(
            telegramUserId: 1001,
            telegramChatId: 2001,
            videoUrl: "https://youtu.be/dQw4w9WgXcQ",
            videoId: "dQw4w9WgXcQ",
            traceId: "trace-delivery",
            cancellationToken: CancellationToken.None,
            videoTitle: "Название для повторной доставки")).RequestId;

        var traceLogger = new TestTraceLogger();
        var notifier = new TestNotifier(new InvalidOperationException("telegram unavailable"));
        var subtitleProvider = new TestSubtitleProvider(new SubtitleResult("subtitle text", "en", "auto", "<xml/>"));
        var aiProvider = new TestAiSummaryProvider(new SummaryResult("summary text", "llama3", "ollama", "v1"));

        using var firstWorker = new SummaryWorker(
            repository,
            subtitleProvider,
            aiProvider,
            notifier,
            new TestMessageBuilder(),
            traceLogger,
            new FakeClock(fixedNow),
            Options.Create(CreateWorkerOptions()));

        await firstWorker.StartAsync(CancellationToken.None);

        try
        {
            await WaitForStatusAsync(options, requestId, "Pending");
        }
        finally
        {
            await firstWorker.StopAsync(CancellationToken.None);
        }

        await using (var retryContext = new AppDbContext(options))
        {
            var request = await retryContext.SummaryRequests.SingleAsync(x => x.Id == requestId);
            var content = await retryContext.SummaryContents.SingleAsync(x => x.RequestId == requestId);
            var events = await retryContext.RequestEvents
                .Where(x => x.RequestId == requestId)
                .Select(x => x.EventType)
                .ToListAsync();

            Assert.Equal("Pending", request.Status);
            Assert.Equal(1, request.RetryCount);
            Assert.Equal(fixedNow.AddMilliseconds(200), request.NextRetryAt);
            Assert.Equal("delivery.telegram_send_failed", request.ErrorCode);
            Assert.Equal("summary text", content.SummaryText);
            Assert.DoesNotContain("DeliverySucceeded", events);
        }

        var resumedAt = fixedNow.AddMilliseconds(250);
        var resumedNotifier = new TestNotifier();
        using var secondWorker = new SummaryWorker(
            new PostgresRequestRepository(new TestDbContextFactory(options), new FakeClock(resumedAt)),
            subtitleProvider,
            aiProvider,
            resumedNotifier,
            new TestMessageBuilder(),
            traceLogger,
            new FakeClock(resumedAt),
            Options.Create(CreateWorkerOptions()));

        await secondWorker.StartAsync(CancellationToken.None);

        try
        {
            await WaitForStatusAsync(options, requestId, "Completed");
        }
        finally
        {
            await secondWorker.StopAsync(CancellationToken.None);
        }

        await using var verifyContext = new AppDbContext(options);
        var finalRequest = await verifyContext.SummaryRequests.SingleAsync(x => x.Id == requestId);
        var finalEvents = await verifyContext.RequestEvents
            .Where(x => x.RequestId == requestId)
            .Select(x => x.EventType)
            .ToListAsync();

        Assert.Equal("Completed", finalRequest.Status);
        Assert.Equal(1, subtitleProvider.CallCount);
        Assert.Equal(1, aiProvider.CallCount);
        Assert.Single(resumedNotifier.Messages);
        Assert.Contains("Название для повторной доставки", resumedNotifier.Messages[0].Message.Text, StringComparison.Ordinal);
        Assert.Contains(traceLogger.Entries, x => x.Message == "delivery_failed" && x.RequestId == requestId);
        Assert.Contains(traceLogger.Entries, x => x.Message == "summary_reused_for_delivery" && x.RequestId == requestId);
        Assert.Contains("DeliverySucceeded", finalEvents);
    }

    [Fact]
    public async Task Worker_RetriesWhenTelegramFormatterFails()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await EnsureCreatedAsync(options);

        var fixedNow = new DateTime(2026, 3, 10, 12, 45, 0, DateTimeKind.Utc);
        var repository = new PostgresRequestRepository(new TestDbContextFactory(options), new FakeClock(fixedNow));
        var requestId = (await repository.CreatePendingRequestAsync(
            telegramUserId: 1001,
            telegramChatId: 2001,
            videoUrl: "https://youtu.be/dQw4w9WgXcQ",
            videoId: "dQw4w9WgXcQ",
            traceId: "trace-formatter",
            cancellationToken: CancellationToken.None)).RequestId;

        var traceLogger = new TestTraceLogger();
        var notifier = new TestNotifier();
        using var worker = new SummaryWorker(
            repository,
            new TestSubtitleProvider(new SubtitleResult("subtitle text", "en", "auto", "<xml/>")),
            new TestAiSummaryProvider(new SummaryResult("summary text", "llama3", "ollama", "v1")),
            notifier,
            new TestMessageBuilder(new TelegramMarkdownFormattingException("formatter failed")),
            traceLogger,
            new FakeClock(fixedNow),
            Options.Create(CreateWorkerOptions()));

        await worker.StartAsync(CancellationToken.None);

        try
        {
            await WaitForStatusAsync(options, requestId, "Pending");
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        await using var verifyContext = new AppDbContext(options);
        var request = await verifyContext.SummaryRequests.SingleAsync(x => x.Id == requestId);
        var content = await verifyContext.SummaryContents.SingleAsync(x => x.RequestId == requestId);
        var events = await verifyContext.RequestEvents
            .Where(x => x.RequestId == requestId)
            .Select(x => x.EventType)
            .ToListAsync();

        Assert.Equal("Pending", request.Status);
        Assert.Equal(1, request.RetryCount);
        Assert.Equal(fixedNow.AddMilliseconds(200), request.NextRetryAt);
        Assert.Equal("delivery.telegram_send_failed", request.ErrorCode);
        Assert.Equal("summary text", content.SummaryText);
        Assert.Empty(notifier.Messages);
        Assert.DoesNotContain("DeliverySucceeded", events);
        Assert.Contains(traceLogger.Entries, x => x.Message == "delivery_failed" && x.RequestId == requestId);
    }

    [Fact]
    public async Task Worker_MapsModelUnavailable_ToWaitingModel()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await EnsureCreatedAsync(options);

        var fixedNow = new DateTime(2026, 3, 10, 13, 0, 0, DateTimeKind.Utc);
        var repository = new PostgresRequestRepository(new TestDbContextFactory(options), new FakeClock(fixedNow));
        var requestId = (await repository.CreatePendingRequestAsync(
            telegramUserId: 1001,
            telegramChatId: 2001,
            videoUrl: "https://youtu.be/dQw4w9WgXcQ",
            videoId: "dQw4w9WgXcQ",
            traceId: "trace-456",
            cancellationToken: CancellationToken.None)).RequestId;

        var notifier = new TestNotifier();
        using var worker = new SummaryWorker(
            repository,
            new TestSubtitleProvider(new SubtitleResult("subtitle text", "ru", "auto", "<xml/>")),
            new TestAiSummaryProvider(new AiSummaryProviderException(AiSummaryErrorCode.ModelUnavailable, "model unavailable")),
            notifier,
            new TestMessageBuilder(),
            new TestTraceLogger(),
            new FakeClock(fixedNow),
            Options.Create(CreateWorkerOptions()));

        await worker.StartAsync(CancellationToken.None);

        try
        {
            await WaitForStatusAsync(options, requestId, "WaitingModel");
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        await using var verifyContext = new AppDbContext(options);
        var request = await verifyContext.SummaryRequests.SingleAsync(x => x.Id == requestId);
        var events = await verifyContext.RequestEvents
            .Where(x => x.RequestId == requestId)
            .Select(x => x.EventType)
            .ToListAsync();

        Assert.Equal("WaitingModel", request.Status);
        Assert.Equal(1, request.RetryCount);
        Assert.Equal(fixedNow.AddMilliseconds(200), request.NextRetryAt);
        Assert.Equal("model unavailable", request.LastModelError);
        Assert.Empty(notifier.Messages);
        Assert.Contains("ModelUnavailable", events);
        Assert.Contains("RetryScheduled", events);
    }

    [Fact]
    public async Task Worker_WaitsForModelAvailability_EvenWhenGeneralRetriesDisabled()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await EnsureCreatedAsync(options);

        var fixedNow = new DateTime(2026, 3, 10, 13, 30, 0, DateTimeKind.Utc);
        var repository = new PostgresRequestRepository(new TestDbContextFactory(options), new FakeClock(fixedNow));
        var requestId = (await repository.CreatePendingRequestAsync(
            telegramUserId: 1001,
            telegramChatId: 2001,
            videoUrl: "https://youtu.be/dQw4w9WgXcQ",
            videoId: "dQw4w9WgXcQ",
            traceId: "trace-waiting-model",
            cancellationToken: CancellationToken.None)).RequestId;

        var traceLogger = new TestTraceLogger();
        var notifier = new TestNotifier();
        using var worker = new SummaryWorker(
            repository,
            new TestSubtitleProvider(new SubtitleResult("subtitle text", "ru", "auto", "<xml/>")),
            new TestAiSummaryProvider(new AiSummaryProviderException(AiSummaryErrorCode.ModelUnavailable, "model unavailable")),
            notifier,
            new TestMessageBuilder(),
            traceLogger,
            new FakeClock(fixedNow),
            Options.Create(CreateWorkerOptions(maxRetryCount: 0, maxModelUnavailableWaitMs: 1_000)));

        await worker.StartAsync(CancellationToken.None);

        try
        {
            await WaitForStatusAsync(options, requestId, "WaitingModel");
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        await using var verifyContext = new AppDbContext(options);
        var request = await verifyContext.SummaryRequests.SingleAsync(x => x.Id == requestId);

        Assert.Equal("WaitingModel", request.Status);
        Assert.Equal(1, request.RetryCount);
        Assert.Equal(fixedNow.AddMilliseconds(200), request.NextRetryAt);
        Assert.Equal("model unavailable", request.LastModelError);
        Assert.Empty(notifier.Messages);
        Assert.Contains(traceLogger.Entries, x => x.Message == "request_waiting_model" && x.RequestId == requestId);
    }

    [Fact]
    public async Task Worker_FailsModelUnavailable_WhenMaxModelWaitExceeded()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await EnsureCreatedAsync(options);

        var fixedNow = new DateTime(2026, 3, 10, 13, 45, 0, DateTimeKind.Utc);
        var repository = new PostgresRequestRepository(new TestDbContextFactory(options), new FakeClock(fixedNow));
        var requestId = (await repository.CreatePendingRequestAsync(
            telegramUserId: 1001,
            telegramChatId: 2001,
            videoUrl: "https://youtu.be/dQw4w9WgXcQ",
            videoId: "dQw4w9WgXcQ",
            traceId: "trace-model-timeout",
            cancellationToken: CancellationToken.None)).RequestId;

        await repository.MarkWaitingModelAsync(
            requestId,
            "trace-model-timeout",
            retryCount: 1,
            nextRetryAt: fixedNow,
            lastModelError: "previous unavailable",
            cancellationToken: CancellationToken.None);

        var traceLogger = new TestTraceLogger();
        var notifier = new TestNotifier();
        using var worker = new SummaryWorker(
            repository,
            new TestSubtitleProvider(new SubtitleResult("subtitle text", "ru", "auto", "<xml/>")),
            new TestAiSummaryProvider(new AiSummaryProviderException(AiSummaryErrorCode.ModelUnavailable, "model unavailable")),
            notifier,
            new TestMessageBuilder(),
            traceLogger,
            new FakeClock(fixedNow),
            Options.Create(CreateWorkerOptions(maxRetryCount: 0, maxModelUnavailableWaitMs: 500)));

        await worker.StartAsync(CancellationToken.None);

        try
        {
            await WaitForStatusAsync(options, requestId, "Failed");
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        await using var verifyContext = new AppDbContext(options);
        var request = await verifyContext.SummaryRequests.SingleAsync(x => x.Id == requestId);

        Assert.Equal("Failed", request.Status);
        Assert.Equal("ai.model_unavailable", request.ErrorCode);
        Assert.Contains("Maximum wait time for model availability", request.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal("model unavailable", request.LastModelError);
        Assert.Equal(1, request.RetryCount);
        Assert.Single(notifier.Messages);
        Assert.Equal(ParseMode.None, notifier.Messages[0].Message.ParseMode);
        Assert.Contains($"RequestId: {requestId}", notifier.Messages[0].Message.Text, StringComparison.Ordinal);
        Assert.Contains("Status: Failed", notifier.Messages[0].Message.Text, StringComparison.Ordinal);
        Assert.Contains("ErrorCode: ai.model_unavailable", notifier.Messages[0].Message.Text, StringComparison.Ordinal);
        Assert.Contains($"ErrorMessage: {request.ErrorMessage}", notifier.Messages[0].Message.Text, StringComparison.Ordinal);
        Assert.Contains(traceLogger.Entries, x => x.Message == "request_failed" && x.RequestId == requestId);
    }

    [Fact]
    public async Task Worker_MapsSubtitleFailure_ToFailed()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await EnsureCreatedAsync(options);

        var fixedNow = new DateTime(2026, 3, 10, 14, 0, 0, DateTimeKind.Utc);
        var repository = new PostgresRequestRepository(new TestDbContextFactory(options), new FakeClock(fixedNow));
        var requestId = (await repository.CreatePendingRequestAsync(
            telegramUserId: 1001,
            telegramChatId: 2001,
            videoUrl: "https://youtu.be/dQw4w9WgXcQ",
            videoId: "dQw4w9WgXcQ",
            traceId: "trace-789",
            cancellationToken: CancellationToken.None)).RequestId;

        var traceLogger = new TestTraceLogger();
        var notifier = new TestNotifier();
        using var worker = new SummaryWorker(
            repository,
            new TestSubtitleProvider(new SubtitleProviderException(SubtitleErrorCode.NoSubtitles, "no subtitles")),
            new TestAiSummaryProvider(new SummaryResult("unused", "llama3", "ollama", "v1")),
            notifier,
            new TestMessageBuilder(),
            traceLogger,
            new FakeClock(fixedNow),
            Options.Create(CreateWorkerOptions()));

        await worker.StartAsync(CancellationToken.None);

        try
        {
            await WaitForStatusAsync(options, requestId, "Failed");
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        await using var verifyContext = new AppDbContext(options);
        var request = await verifyContext.SummaryRequests.SingleAsync(x => x.Id == requestId);
        var content = await verifyContext.SummaryContents.SingleOrDefaultAsync(x => x.RequestId == requestId);
        var events = await verifyContext.RequestEvents
            .Where(x => x.RequestId == requestId)
            .Select(x => x.EventType)
            .ToListAsync();

        Assert.Equal("Failed", request.Status);
        Assert.Equal("subtitle.no_subtitles", request.ErrorCode);
        Assert.Equal("no subtitles", request.ErrorMessage);
        Assert.Null(content);
        Assert.Single(notifier.Messages);
        Assert.Equal(ParseMode.None, notifier.Messages[0].Message.ParseMode);
        Assert.Contains("Status: Failed", notifier.Messages[0].Message.Text, StringComparison.Ordinal);
        Assert.Contains("ErrorCode: subtitle.no_subtitles", notifier.Messages[0].Message.Text, StringComparison.Ordinal);
        Assert.Contains("ErrorMessage: no subtitles", notifier.Messages[0].Message.Text, StringComparison.Ordinal);
        Assert.Contains("NonRecoverableError", events);
        Assert.Contains(traceLogger.Entries, x => x.Message == "request_failed" && x.RequestId == requestId);
    }

    [Fact]
    public async Task Worker_LeavesRequestFailed_WhenFailureNotificationSendFails()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        await EnsureCreatedAsync(options);

        var fixedNow = new DateTime(2026, 3, 10, 14, 15, 0, DateTimeKind.Utc);
        var repository = new PostgresRequestRepository(new TestDbContextFactory(options), new FakeClock(fixedNow));
        var requestId = (await repository.CreatePendingRequestAsync(
            telegramUserId: 1001,
            telegramChatId: 2001,
            videoUrl: "https://youtu.be/dQw4w9WgXcQ",
            videoId: "dQw4w9WgXcQ",
            traceId: "trace-failure-notify",
            cancellationToken: CancellationToken.None)).RequestId;

        var traceLogger = new TestTraceLogger();
        using var worker = new SummaryWorker(
            repository,
            new TestSubtitleProvider(new SubtitleProviderException(SubtitleErrorCode.NoSubtitles, "no subtitles")),
            new TestAiSummaryProvider(new SummaryResult("unused", "llama3", "ollama", "v1")),
            new TestNotifier(new InvalidOperationException("telegram unavailable")),
            new TestMessageBuilder(),
            traceLogger,
            new FakeClock(fixedNow),
            Options.Create(CreateWorkerOptions()));

        await worker.StartAsync(CancellationToken.None);

        try
        {
            await WaitForStatusAsync(options, requestId, "Failed");
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }

        await using var verifyContext = new AppDbContext(options);
        var request = await verifyContext.SummaryRequests.SingleAsync(x => x.Id == requestId);

        Assert.Equal("Failed", request.Status);
        Assert.Equal("subtitle.no_subtitles", request.ErrorCode);
        Assert.Equal("no subtitles", request.ErrorMessage);
        Assert.Contains(traceLogger.Entries, x => x.Message == "failure_notification_failed" && x.RequestId == requestId);
    }

    private static WorkerOptions CreateWorkerOptions(
        int pollIntervalMs = 10,
        int batchSize = 1,
        int maxRetryCount = 3,
        int retryBaseDelayMs = 200,
        int maxModelUnavailableWaitMs = 259_200_000)
    {
        return new WorkerOptions
        {
            PollIntervalMs = pollIntervalMs,
            BatchSize = batchSize,
            MaxRetryCount = maxRetryCount,
            RetryBaseDelayMs = retryBaseDelayMs,
            MaxModelUnavailableWaitMs = maxModelUnavailableWaitMs
        };
    }

    private static async Task EnsureCreatedAsync(DbContextOptions<AppDbContext> options)
    {
        await using var context = new AppDbContext(options);
        await context.Database.EnsureCreatedAsync();
    }

    private static async Task WaitForStatusAsync(DbContextOptions<AppDbContext> options, Guid requestId, string expectedStatus)
    {
        var timeoutAt = DateTime.UtcNow.AddSeconds(3);
        while (DateTime.UtcNow < timeoutAt)
        {
            await using var context = new AppDbContext(options);
            var request = await context.SummaryRequests.SingleAsync(x => x.Id == requestId);
            if (string.Equals(request.Status, expectedStatus, StringComparison.Ordinal))
            {
                return;
            }

            await Task.Delay(20);
        }

        throw new TimeoutException($"Request {requestId} did not reach status '{expectedStatus}'.");
    }

    private sealed class TestDbContextFactory : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> _options;

        public TestDbContextFactory(DbContextOptions<AppDbContext> options)
        {
            _options = options;
        }

        public AppDbContext CreateDbContext()
        {
            return new AppDbContext(_options);
        }

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(CreateDbContext());
        }
    }

    private sealed class FakeClock : ISystemClock
    {
        private readonly DateTime _now;

        public FakeClock(DateTime now)
        {
            _now = now;
        }

        public DateTime UtcNow => _now;
    }

    private sealed class TestSubtitleProvider : ISubtitleProvider
    {
        public int CallCount { get; private set; }
        private readonly SubtitleResult? _result;
        private readonly Exception? _exception;

        public TestSubtitleProvider(SubtitleResult result)
        {
            _result = result;
        }

        public TestSubtitleProvider(Exception exception)
        {
            _exception = exception;
        }

        public Task<SubtitleResult> GetAutoSubtitlesAsync(string videoUrl, string traceId, CancellationToken cancellationToken)
        {
            CallCount++;
            if (_exception is not null)
            {
                return Task.FromException<SubtitleResult>(_exception);
            }

            return Task.FromResult(_result!);
        }
    }

    private sealed class TestAiSummaryProvider : IAiSummaryProvider
    {
        public int CallCount { get; private set; }
        private readonly SummaryResult? _result;
        private readonly Exception? _exception;

        public TestAiSummaryProvider(SummaryResult result)
        {
            _result = result;
        }

        public TestAiSummaryProvider(Exception exception)
        {
            _exception = exception;
        }

        public Task<SummaryResult> GenerateSummaryAsync(string subtitleText, string? language, string traceId, CancellationToken cancellationToken)
        {
            CallCount++;
            if (_exception is not null)
            {
                return Task.FromException<SummaryResult>(_exception);
            }

            return Task.FromResult(_result!);
        }
    }

    private sealed class TestMessageBuilder : ITelegramSummaryMessageBuilder
    {
        private readonly Exception? _exception;

        public TestMessageBuilder(Exception? exception = null)
        {
            _exception = exception;
        }

        public List<MessageBuildCall> Calls { get; } = [];
        public bool CanBuildRich { get; init; }
        public bool SplitRich { get; init; }
        public int LegacyPartCount { get; init; } = 1;

        public IReadOnlyList<TelegramRichSummaryPart> BuildRichMessages(
            string videoTitle, string videoUrl, string? channelTitle, string summaryText)
        {
            if (!CanBuildRich)
            {
                return [];
            }

            var paragraphs = SplitRich ? summaryText.Split("\n\n") : [summaryText];
            return paragraphs.Select(paragraph => new TelegramRichSummaryPart(
                TelegramOutgoingMessage.RichMarkdown($"{videoTitle}\n{channelTitle}\n{videoUrl}\n\n{paragraph}"),
                paragraph)).ToArray();
        }

        public Task<IReadOnlyList<TelegramOutgoingMessage>> BuildMessagesAsync(
            string videoTitle,
            string videoUrl,
            string? channelTitle,
            string summaryText,
            CancellationToken cancellationToken)
        {
            Calls.Add(new MessageBuildCall(videoTitle, summaryText));

            if (_exception is not null)
            {
                return Task.FromException<IReadOnlyList<TelegramOutgoingMessage>>(_exception);
            }

            return Task.FromResult<IReadOnlyList<TelegramOutgoingMessage>>(
                Enumerable.Repeat(TelegramOutgoingMessage.MarkdownV2($"*{videoTitle}*\n{channelTitle}\n{videoUrl}\n\n{summaryText}"),
                    LegacyPartCount).ToArray());
        }
    }

    private sealed class TestNotifier : ITelegramNotifier
    {
        private readonly Exception? _exception;
        private readonly Exception? _richException;

        public TestNotifier(Exception? exception = null, Exception? richException = null)
        {
            _exception = exception;
            _richException = richException;
        }

        public List<TelegramOutgoingMessage> Attempts { get; } = [];
        public List<(long ChatId, TelegramOutgoingMessage Message)> Messages { get; } = [];
        public List<(long ChatId, int MessageId)> Deleted { get; } = [];
        public bool FailSecondLegacyPart { get; init; }
        public int RichPartToReject { get; init; } = 1;
        public int MessageCountAtCleanup { get; private set; }
        public TaskCompletionSource CleanupFinished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<int> SendMessageAsync(long chatId, TelegramOutgoingMessage message, CancellationToken cancellationToken)
        {
            Attempts.Add(message);
            if (message.IsRich && _richException is not null
                && Attempts.Count(attempt => attempt.IsRich) == RichPartToReject)
            {
                return Task.FromException<int>(_richException);
            }

            if (_exception is not null)
            {
                return Task.FromException<int>(_exception);
            }

            if (FailSecondLegacyPart && message.ParseMode == ParseMode.MarkdownV2 && Messages.Count == 1)
            {
                return Task.FromException<int>(new TimeoutException());
            }

            Messages.Add((chatId, message));
            return Task.FromResult(Messages.Count);
        }

        public Task DeleteMessagesBestEffortAsync(long chatId, IReadOnlyList<int> messageIds, CancellationToken cancellationToken)
        {
            MessageCountAtCleanup = Messages.Count;
            Deleted.AddRange(messageIds.Select(id => (chatId, id)));
            CleanupFinished.SetResult();
            return Task.CompletedTask;
        }
    }

    private sealed class TestTraceLogger : ITraceLogger
    {
        public List<TraceEntry> Entries { get; } = [];

        public Task InfoAsync(
            string component,
            string message,
            string? traceId = null,
            Guid? requestId = null,
            object? details = null,
            CancellationToken cancellationToken = default)
        {
            Entries.Add(new TraceEntry("INFO", component, message, traceId, requestId));
            return Task.CompletedTask;
        }

        public Task ErrorAsync(
            string component,
            string message,
            Exception exception,
            string? traceId = null,
            Guid? requestId = null,
            object? details = null,
            CancellationToken cancellationToken = default)
        {
            Entries.Add(new TraceEntry("ERROR", component, message, traceId, requestId));
            return Task.CompletedTask;
        }
    }

    private sealed record MessageBuildCall(string VideoTitle, string SummaryText);
    private sealed record TraceEntry(string Level, string Component, string Message, string? TraceId, Guid? RequestId);
}
