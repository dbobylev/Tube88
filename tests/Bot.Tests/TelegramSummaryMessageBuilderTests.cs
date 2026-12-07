using System.Text;
using Bot.Summary;
using Bot.Telegram;
using Microsoft.Extensions.Options;
using Telegram.Bot.Types.Enums;

namespace Bot.Tests;

public sealed class TelegramSummaryMessageBuilderTests
{
    private const string VideoUrl = "https://www.youtube.com/watch?v=dQw4w9WgXcQ";

    [Fact]
    public void BuildRichMessages_CountsUtf8AndHeader_WithoutLegacyFormatting()
    {
        var formatter = new TestFormatter(["legacy"]);
        var builder = new TelegramSummaryMessageBuilder(
            formatter, Options.Create(new OllamaOptions { StripThinkingFromTelegram = true }));
        const string title = "Видео </summary> [&]\n🙂";
        const string channel = "Канал </details> ** &";
        var minimal = Assert.Single(builder.BuildRichMessages(title, VideoUrl, channel, "x"));
        var headerBytes = Encoding.UTF8.GetByteCount(minimal.Message.Text) - 1;
        var cyrillicCount = (32_768 - headerBytes) / 2;
        var maximum = new string('я', cyrillicCount) + new string('x', (32_768 - headerBytes) % 2);

        var example = Assert.Single(
            builder.BuildRichMessages(title, VideoUrl, channel, "private reasoning</think>" + maximum)).Message;
        Assert.True(example.IsRich);
        Assert.StartsWith("<details><summary>Видео &#60;/summary&#62; &#91;&#38;&#93; 🙂</summary>\n\n" +
            $"**Канал**: Канал &#60;/details&#62; &#42;&#42; &#38;  \n**Ссылка**: <{VideoUrl}>\n\n",
            example.Text, StringComparison.Ordinal);
        Assert.EndsWith("</details>", example.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("RequestId:", example.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("private reasoning", example.Text, StringComparison.Ordinal);
        Assert.Equal(32_768, Encoding.UTF8.GetByteCount(example.Text));
        Assert.Empty(builder.BuildRichMessages(title, VideoUrl, channel, maximum + "x"));
        Assert.Empty(formatter.MaxUtf16Lengths);
    }

    [Fact]
    public void BuildRichMessages_BalancesPartsAndPreservesMarkdownBlocks()
    {
        var formatter = new TestFormatter(["legacy"]);
        var builder = new TelegramSummaryMessageBuilder(formatter, Options.Create(new OllamaOptions()));
        var first = string.Join("\r\n\r\n", new string('а', 4000), new string('б', 4800));
        var code = "```text\n" + new string('в', 2900) + "\n\n" + new string('г', 4000) + "\n```";
        var table = $"| Заголовок |\n| --- |\n| {new string('д', 4300)} |";
        var list = "- " + new string('е', 4400) + "\n\n  Продолжение пункта";
        var second = $"## Код\n\n{code}";
        var third = $"## Таблица\n\n{table}\n\n{list}";
        var summary = string.Join("\n\n", first, second, third);

        var parts = builder.BuildRichMessages("Видео", VideoUrl, "Канал", summary);

        Assert.Equal(2, parts.Count);
        Assert.Equal(summary, string.Concat(parts.Select(part => part.Markdown)));
        Assert.All(parts, part => Assert.InRange(Encoding.UTF8.GetByteCount(part.Message.Text), 17_000, 32_768));
        Assert.All(new[] { second, table, list }, block =>
            Assert.Single(parts, part => part.Markdown.Contains(block, StringComparison.Ordinal)));
        Assert.Contains(" · 1/2</summary>", parts[0].Message.Text, StringComparison.Ordinal);
        Assert.Contains(" · 2/2</summary>", parts[1].Message.Text, StringComparison.Ordinal);
        Assert.Empty(formatter.MaxUtf16Lengths);
    }

    [Fact]
    public void BuildRichMessages_KeepsThePartsNearEqualInsteadOfFillingTheFirstOne()
    {
        var builder = new TelegramSummaryMessageBuilder(new TestFormatter(["legacy"]), Options.Create(new OllamaOptions()));
        var paragraph = new string('я', 4500);
        var summary = string.Join("\n\n", paragraph, paragraph, paragraph, paragraph);

        var parts = builder.BuildRichMessages("Видео", VideoUrl, null, summary);

        Assert.Equal(2, parts.Count);
        Assert.Equal(paragraph + "\n\n" + paragraph + "\n\n", parts[0].Markdown);
        Assert.Equal(paragraph + "\n\n" + paragraph, parts[1].Markdown);
    }

    [Fact]
    public async Task BuildMessagesAsync_UsesFormatterOutput_AndBuildsHeaders()
    {
        var formatter = new TestFormatter(["chunk one", "chunk two"]);
        var builder = new TelegramSummaryMessageBuilder(formatter, Options.Create(new OllamaOptions()));
        var messages = await builder.BuildMessagesAsync(
            "Видео [1]\n_*",
            VideoUrl,
            "Канал [1]",
            "  summary **text**  ",
            CancellationToken.None);

        Assert.Equal("summary **text**", formatter.LastMarkdown);
        const string firstHeader = "*Видео \\[1\\] \\_\\* · 1/2*\n\n*Канал*: Канал \\[1\\]\n" +
            "*Ссылка*: [https://www\\.youtube\\.com/watch?v\\=dQw4w9WgXcQ](" + VideoUrl + ")\n\n";
        Assert.Equal(3500 - firstHeader.Length, formatter.LastMaxUtf16Length);
        Assert.Equal(2, messages.Count);
        Assert.Equal(ParseMode.MarkdownV2, messages[0].ParseMode);
        Assert.Equal(ParseMode.MarkdownV2, messages[1].ParseMode);
        Assert.StartsWith(firstHeader, messages[0].Text, StringComparison.Ordinal);
        Assert.EndsWith("chunk one", messages[0].Text, StringComparison.Ordinal);
        Assert.StartsWith("*Видео \\[1\\] \\_\\* · 2/2*\n\n", messages[1].Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Ссылка", messages[1].Text, StringComparison.Ordinal);
        Assert.EndsWith("chunk two", messages[1].Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BuildMessagesAsync_UsesPlaceholder_WhenSummaryIsEmpty()
    {
        var formatter = new TestFormatter(["formatted empty summary"]);
        var builder = new TelegramSummaryMessageBuilder(formatter, Options.Create(new OllamaOptions()));

        var messages = await builder.BuildMessagesAsync(
            "Видео",
            VideoUrl,
            null,
            "   ",
            CancellationToken.None);

        Assert.False(string.IsNullOrWhiteSpace(formatter.LastMarkdown));
        Assert.DoesNotContain("Канал", Assert.Single(messages).Text, StringComparison.Ordinal);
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

        await builder.BuildMessagesAsync("Видео", VideoUrl, null, summary, CancellationToken.None);

        Assert.Equal(expectedMarkdown, formatter.LastMarkdown);
    }

    [Fact]
    public async Task BuildMessagesAsync_RetriesWithSmallerChunks_WhenFormattedMessageExceedsLimit()
    {
        var oversizedChunk = new string('x', 3_600);
        var safeChunk = new string('y', 3_300);
        var formatter = new TestFormatter((_, maxUtf16Length) =>
            maxUtf16Length >= 3300
                ? [oversizedChunk]
                : [safeChunk]);
        var builder = new TelegramSummaryMessageBuilder(formatter, Options.Create(new OllamaOptions()));

        var messages = await builder.BuildMessagesAsync(
            "Видео",
            VideoUrl,
            null,
            "summary",
            CancellationToken.None);

        Assert.Equal(2, formatter.MaxUtf16Lengths.Count);
        Assert.True(formatter.MaxUtf16Lengths[1] < formatter.MaxUtf16Lengths[0]);
        var message = Assert.Single(messages);
        Assert.Equal(ParseMode.MarkdownV2, message.ParseMode);
        Assert.EndsWith(safeChunk, message.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BuildMessagesAsync_TruncatesLongTitleWithoutSplittingUnicode()
    {
        var title = string.Concat(Enumerable.Repeat("🙂", 201));
        var formatter = new TestFormatter((_, limit) => [new string('x', limit), "continued"]);
        var builder = new TelegramSummaryMessageBuilder(formatter, Options.Create(new OllamaOptions()));

        var messages = await builder.BuildMessagesAsync(title, VideoUrl, null, "summary", CancellationToken.None);

        var expectedTitle = string.Concat(Enumerable.Repeat("🙂", 199)) + "…";
        Assert.StartsWith($"*{expectedTitle} · 1/2*\n\n", messages[0].Text, StringComparison.Ordinal);
        Assert.Equal(3500, messages[0].Text.Length);
        Assert.StartsWith($"<details><summary>{expectedTitle}</summary>\n\n**Ссылка**: <{VideoUrl}>",
            Assert.Single(builder.BuildRichMessages(title, VideoUrl, null, "summary")).Message.Text, StringComparison.Ordinal);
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
