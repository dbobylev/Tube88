using Bot.Telegram;
using Telegram.Bot.Types.Enums;

namespace Bot.Tests;

public sealed class TelegramSummaryMessageBuilderTests
{
    [Fact]
    public async Task BuildMessagesAsync_UsesFormatterOutput_AndBuildsHeaders()
    {
        var formatter = new TestFormatter(["chunk one", "chunk two"]);
        var builder = new TelegramSummaryMessageBuilder(formatter);
        var requestId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

        var messages = await builder.BuildMessagesAsync(
            requestId,
            "  summary **text**  ",
            CancellationToken.None);

        Assert.Equal("summary **text**", formatter.LastMarkdown);
        Assert.Equal(
            3500 - "*Продолжение саммари 999/999*\nRequestId: `00000000-0000-0000-0000-000000000000`\n\n".Length,
            formatter.LastMaxUtf16Length);
        Assert.Equal(2, messages.Count);
        Assert.Equal(ParseMode.MarkdownV2, messages[0].ParseMode);
        Assert.Equal(ParseMode.MarkdownV2, messages[1].ParseMode);
        Assert.StartsWith("*Саммари готово*", messages[0].Text, StringComparison.Ordinal);
        Assert.Contains("RequestId: `aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa`", messages[0].Text, StringComparison.Ordinal);
        Assert.EndsWith("chunk one", messages[0].Text, StringComparison.Ordinal);
        Assert.StartsWith("*Продолжение саммари 2/2*", messages[1].Text, StringComparison.Ordinal);
        Assert.EndsWith("chunk two", messages[1].Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BuildMessagesAsync_UsesPlaceholder_WhenSummaryIsEmpty()
    {
        var formatter = new TestFormatter(["formatted empty summary"]);
        var builder = new TelegramSummaryMessageBuilder(formatter);

        var messages = await builder.BuildMessagesAsync(
            Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            "   ",
            CancellationToken.None);

        Assert.Equal("Саммари пустое.", formatter.LastMarkdown);
        Assert.Single(messages);
    }

    private sealed class TestFormatter : ITelegramMarkdownFormatter
    {
        private readonly IReadOnlyList<string> _chunks;

        public TestFormatter(IReadOnlyList<string> chunks)
        {
            _chunks = chunks;
        }

        public string? LastMarkdown { get; private set; }
        public int LastMaxUtf16Length { get; private set; }

        public Task<IReadOnlyList<string>> FormatAsync(
            string markdown,
            int maxUtf16Length,
            CancellationToken cancellationToken)
        {
            LastMarkdown = markdown;
            LastMaxUtf16Length = maxUtf16Length;
            return Task.FromResult(_chunks);
        }
    }
}
