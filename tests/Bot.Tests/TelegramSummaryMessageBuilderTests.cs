using Bot.Telegram;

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
        Assert.StartsWith("Саммари готово", messages[0], StringComparison.Ordinal);
        Assert.Contains("Продолжение саммари (2/", messages[1], StringComparison.Ordinal);
        Assert.All(messages, message => Assert.True(message.Length <= 3500));
    }
}
