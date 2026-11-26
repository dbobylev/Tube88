using System.Text;
using Bot.Summary;
using Bot.Telegram;
using Microsoft.Extensions.Options;
using Telegram.Bot.Types.Enums;

namespace Bot.Tests;

public sealed class TelegramSummaryMessageBuilderTests
{
    [Fact]
    public void TryBuildRichMessage_CountsUnicodeAndHeader_WithoutLegacyFormatting()
    {
        var formatter = new TestFormatter(["legacy"]);
        var builder = new TelegramSummaryMessageBuilder(
            formatter, Options.Create(new OllamaOptions { StripThinkingFromTelegram = true }));
        var requestId = Guid.Empty;
        var minimal = builder.TryBuildRichMessage(requestId, "x")!;
        var headerLength = minimal.Text.EnumerateRunes().Count() - 1;
        var maximum = string.Concat(Enumerable.Repeat("🙂", 32_768 - headerLength));

        var example = builder.TryBuildRichMessage(requestId, "private reasoning</think>" + new string('я', 31_227));
        Assert.NotNull(example);
        Assert.True(example.IsRich);
        Assert.StartsWith("<details><summary>Саммари готово · раскрыть</summary>", example.Text, StringComparison.Ordinal);
        Assert.EndsWith("</details>", example.Text, StringComparison.Ordinal);
        Assert.Contains($"RequestId: `{requestId}`", example.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("private reasoning", example.Text, StringComparison.Ordinal);
        Assert.NotNull(builder.TryBuildRichMessage(requestId, maximum));
        Assert.Null(builder.TryBuildRichMessage(requestId, maximum + "🙂"));
        Assert.Empty(formatter.MaxUtf16Lengths);
    }

    [Fact]
    public async Task BuildMessagesAsync_UsesFormatterOutput_AndBuildsHeaders()
    {
        var formatter = new TestFormatter(["chunk one", "chunk two"]);
        var builder = new TelegramSummaryMessageBuilder(formatter, Options.Create(new OllamaOptions()));
        var requestId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

        var messages = await builder.BuildMessagesAsync(
            requestId,
            "  summary **text**  ",
            CancellationToken.None);

        Assert.Equal("summary **text**", formatter.LastMarkdown);
        Assert.Equal(3419, formatter.LastMaxUtf16Length);
        Assert.Equal(2, messages.Count);
        Assert.Equal(ParseMode.MarkdownV2, messages[0].ParseMode);
        Assert.Equal(ParseMode.MarkdownV2, messages[1].ParseMode);
        Assert.Contains("RequestId: `aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa`", messages[0].Text, StringComparison.Ordinal);
        Assert.EndsWith("chunk one", messages[0].Text, StringComparison.Ordinal);
        Assert.Contains("2/2", messages[1].Text, StringComparison.Ordinal);
        Assert.EndsWith("chunk two", messages[1].Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BuildMessagesAsync_UsesPlaceholder_WhenSummaryIsEmpty()
    {
        var formatter = new TestFormatter(["formatted empty summary"]);
        var builder = new TelegramSummaryMessageBuilder(formatter, Options.Create(new OllamaOptions()));

        var messages = await builder.BuildMessagesAsync(
            Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            "   ",
            CancellationToken.None);

        Assert.False(string.IsNullOrWhiteSpace(formatter.LastMarkdown));
        Assert.Single(messages);
    }

    [Theory]
    [InlineData(true, "Reasoning\n</think>\n\n**Summary**", "**Summary**")]
    [InlineData(true, "Reasoning<think/> First </think> second", "First </think> second")]
    [InlineData(true, "Plain **summary**", "Plain **summary**")]
    [InlineData(true, "Reasoning</think>  ", "Саммари пустое.")]
    [InlineData(false, "Reasoning</think> Summary", "Reasoning</think> Summary")]
    public async Task BuildMessagesAsync_RespectsThinkingRemovalFlag(
        bool stripThinking,
        string summary,
        string expectedMarkdown)
    {
        var formatter = new TestFormatter(["formatted summary"]);
        var builder = new TelegramSummaryMessageBuilder(
            formatter,
            Options.Create(new OllamaOptions { StripThinkingFromTelegram = stripThinking }));

        await builder.BuildMessagesAsync(Guid.NewGuid(), summary, CancellationToken.None);

        Assert.Equal(expectedMarkdown, formatter.LastMarkdown);
    }

    [Fact]
    public async Task BuildMessagesAsync_RetriesWithSmallerChunks_WhenFormattedMessageExceedsLimit()
    {
        var oversizedChunk = new string('x', 3_600);
        var safeChunk = new string('y', 3_300);
        var formatter = new TestFormatter((_, maxUtf16Length) =>
            maxUtf16Length >= 3400
                ? [oversizedChunk]
                : [safeChunk]);
        var builder = new TelegramSummaryMessageBuilder(formatter, Options.Create(new OllamaOptions()));

        var messages = await builder.BuildMessagesAsync(
            Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            "summary",
            CancellationToken.None);

        Assert.Equal(2, formatter.MaxUtf16Lengths.Count);
        Assert.True(formatter.MaxUtf16Lengths[1] < formatter.MaxUtf16Lengths[0]);
        var message = Assert.Single(messages);
        Assert.Equal(ParseMode.MarkdownV2, message.ParseMode);
        Assert.EndsWith(safeChunk, message.Text, StringComparison.Ordinal);
    }

    private sealed class TestFormatter : ITelegramMarkdownFormatter
    {
        private readonly Func<string, int, IReadOnlyList<string>> _handler;

        public TestFormatter(IReadOnlyList<string> chunks)
        {
            _handler = (_, _) => chunks;
        }

        public TestFormatter(Func<string, int, IReadOnlyList<string>> handler)
        {
            _handler = handler;
        }

        public string? LastMarkdown { get; private set; }
        public int LastMaxUtf16Length { get; private set; }
        public List<int> MaxUtf16Lengths { get; } = [];

        public Task<IReadOnlyList<string>> FormatAsync(
            string markdown,
            int maxUtf16Length,
            CancellationToken cancellationToken)
        {
            LastMarkdown = markdown;
            LastMaxUtf16Length = maxUtf16Length;
            MaxUtf16Lengths.Add(maxUtf16Length);
            return Task.FromResult(_handler(markdown, maxUtf16Length));
        }
    }
}
