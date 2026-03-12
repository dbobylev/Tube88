using Bot.Telegram;
using Telegram.Bot.Types.Enums;

namespace Bot.Tests;

public sealed class TelegramSummaryMessageBuilderTests
{
    [Fact]
    public void BuildMessages_SplitsLongSummary_IntoOrderedChunks()
    {
        var requestId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var summaryText = string.Join("\n\n", Enumerable.Repeat(new string('x', 1200), 4));

        var messages = TelegramSummaryMessageBuilder.BuildMessages(requestId, summaryText);

        Assert.True(messages.Count >= 2);
        Assert.StartsWith("*Саммари готово*", messages[0].Text, StringComparison.Ordinal);
        Assert.Contains("Продолжение саммари 2/", messages[1].Text, StringComparison.Ordinal);
        Assert.All(messages, message =>
        {
            Assert.Equal(ParseMode.MarkdownV2, message.ParseMode);
            Assert.True(message.Text.Length <= 3500);
        });
    }

    [Fact]
    public void BuildMessages_EscapesMarkdownV2SpecialCharacters()
    {
        var requestId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

        var messages = TelegramSummaryMessageBuilder.BuildMessages(requestId, "Пункт #1: check_list (v2)!");

        var message = Assert.Single(messages);
        Assert.Equal(ParseMode.MarkdownV2, message.ParseMode);
        Assert.Contains(@"Пункт \#1: check\_list \(v2\)\!", message.Text, StringComparison.Ordinal);
    }
}
