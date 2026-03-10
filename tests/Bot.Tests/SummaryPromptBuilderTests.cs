using Bot.Summary;

namespace Bot.Tests;

public sealed class SummaryPromptBuilderTests
{
    [Fact]
    public void Build_UsesRussianOutputLanguage_WhenLanguageIsRu()
    {
        var prompt = SummaryPromptBuilder.Build("Текст субтитров", "ru");

        Assert.Contains("Output language: Russian.", prompt, StringComparison.Ordinal);
        Assert.Contains("Key points", prompt, StringComparison.Ordinal);
        Assert.Contains("Conclusions", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_UsesEnglishOutputLanguage_WhenLanguageIsEn()
    {
        var prompt = SummaryPromptBuilder.Build("Subtitle text", "en");

        Assert.Contains("Output language: English.", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_UsesMixedLanguageRule_WhenLanguageIsMixed()
    {
        var prompt = SummaryPromptBuilder.Build("Mixed transcript", "mixed");

        Assert.Contains("dominant language", prompt, StringComparison.OrdinalIgnoreCase);
    }
}
