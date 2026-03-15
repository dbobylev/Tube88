using System.Text;
using Bot.Summary;

namespace Bot.Tests;

public sealed class SummaryInputLimiterTests
{
    [Fact]
    public void LimitUtf8_DoesNotTrim_WhenInputFitsLimit()
    {
        var input = "short input";

        var output = SummaryInputLimiter.LimitUtf8(input, 1024, out var truncated);

        Assert.False(truncated);
        Assert.Equal(input, output);
    }

    [Fact]
    public void LimitUtf8_Trims_WhenInputExceedsLimit()
    {
        var input = new string('Я', 1000);

        var output = SummaryInputLimiter.LimitUtf8(input, 100, out var truncated);

        Assert.True(truncated);
        Assert.True(Encoding.UTF8.GetByteCount(output) <= 100);
        Assert.True(output.Length < input.Length);
    }

    [Fact]
    public void SplitUtf8_SplitsOnNaturalBoundaries_WithoutLosingContent()
    {
        var input = "first line\nsecond line\nthird line";

        var chunks = SummaryInputLimiter.SplitUtf8(input, Encoding.UTF8.GetByteCount("second line"));

        Assert.Equal(["first line", "second line", "third line"], chunks);
    }

    [Fact]
    public void SplitUtf8_ReturnsSingleChunk_WhenInputFitsLimit()
    {
        var input = "first line\nsecond line\nthird line";

        var chunks = SummaryInputLimiter.SplitUtf8(input, Encoding.UTF8.GetByteCount(input) + 10);

        var chunk = Assert.Single(chunks);
        Assert.Equal(input, chunk);
    }

    [Fact]
    public void SplitUtf8_SplitsLargeInputIntoApproximatelyEqualChunks()
    {
        var input = string.Join(
            ' ',
            Enumerable.Range(1, 12).Select(static index => $"word{index:00}"));

        var chunks = SummaryInputLimiter.SplitUtf8(input, 30);
        var chunkSizes = chunks.Select(Encoding.UTF8.GetByteCount).ToArray();

        Assert.Equal(3, chunks.Count);
        Assert.Equal(
            ["word01 word02 word03 word04", "word05 word06 word07 word08", "word09 word10 word11 word12"],
            chunks);
        Assert.All(chunkSizes, static size => Assert.InRange(size, 1, 30));
        Assert.True(chunkSizes.Max() - chunkSizes.Min() <= 1);
    }
}
