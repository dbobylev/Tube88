using Bot.Summary;

namespace Bot.Tests;

public sealed class SummaryPromptBuilderTests
{
    [Fact]
    public void Build_AlwaysRequestsRussianOutput()
    {
        var prompt = SummaryPromptBuilder.Build("Subtitle text");

        Assert.Contains("Всегда отвечай на русском языке", prompt, StringComparison.Ordinal);
        Assert.Contains("Ключевые тезисы", prompt, StringComparison.Ordinal);
        Assert.Contains("Вывод", prompt, StringComparison.Ordinal);
        Assert.Contains("Subtitle text", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_ThrowsArgumentException_WhenTranscriptIsBlank()
    {
        var ex = Assert.Throws<ArgumentException>(() => SummaryPromptBuilder.Build(" "));

        Assert.Equal("transcript", ex.ParamName);
    }
}
