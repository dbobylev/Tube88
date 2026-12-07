using Bot.Summary;

namespace Bot.Tests;

public sealed class SummaryPromptBuilderTests
{
    [Fact]
    public void Build_AlwaysRequestsRussianOutput()
    {
        var prompt = SummaryPromptBuilder.Build("Subtitle text");

        Assert.Contains("Всегда отвечай на русском языке", prompt, StringComparison.Ordinal);
        Assert.Contains("Транскрипт", prompt, StringComparison.Ordinal);
        Assert.Contains("Subtitle text", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_ThrowsArgumentException_WhenTranscriptIsBlank()
    {
        var ex = Assert.Throws<ArgumentException>(() => SummaryPromptBuilder.Build(" "));

        Assert.Equal("transcript", ex.ParamName);
    }

    [Fact]
    public void LengthGuidance_AppliesOnlyToFinalSummaries()
    {
        const string lengthGuidance = "12–18 тысяч знаков";
        const string transcript = "Subtitle text";
        string[] partialSummaries = ["First summary", "Second summary"];

        Assert.Contains(lengthGuidance, SummaryPromptBuilder.BuildChunkSummary(transcript, 1, 1), StringComparison.Ordinal);
        Assert.DoesNotContain(lengthGuidance, SummaryPromptBuilder.BuildChunkSummary(transcript, 1, 2), StringComparison.Ordinal);
        Assert.Contains(lengthGuidance, SummaryPromptBuilder.BuildMergePrompt(partialSummaries), StringComparison.Ordinal);
        Assert.DoesNotContain(lengthGuidance, SummaryPromptBuilder.BuildMergePrompt(partialSummaries, isFinalMerge: false), StringComparison.Ordinal);
    }
}
