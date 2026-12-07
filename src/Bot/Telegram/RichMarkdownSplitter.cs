using System.Text;
using Markdig;
using Markdig.Syntax;

namespace Bot.Telegram;

internal static class RichMarkdownSplitter
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UsePipeTables().Build();

    public static IReadOnlyList<string> Split(string markdown, Func<int, int, int> getBodyLimit)
    {
        var boundaries = FindBoundaries(markdown);
        var blockCount = boundaries.Count - 1;
        var partCount = 2;
        while (true)
        {
            var requiredParts = CountParts(partCount);
            if (requiredParts == 0)
            {
                return [];
            }

            // The total in the header can grow by a digit and change what fits.
            if (requiredParts == partCount)
            {
                break;
            }

            partCount = requiredParts;
        }

        // Work backwards to find how much text each remaining group of parts can hold.
        var earliestStarts = new int[partCount + 1];
        earliestStarts[partCount] = blockCount;
        for (var part = partCount - 1; part >= 0; part--)
        {
            var end = earliestStarts[part + 1];
            var start = end - 1;
            var limit = getBodyLimit(part + 1, partCount);
            while (start > part && ByteCount(start - 1, end) <= limit)
            {
                start--;
            }

            earliestStarts[part] = start;
        }

        var parts = new List<string>(partCount);
        var firstBlock = 0;
        for (var part = 0; part < partCount; part++)
        {
            var remainingParts = partCount - part - 1;
            var target = (double)ByteCount(firstBlock, blockCount) / (remainingParts + 1);
            var limit = getBodyLimit(part + 1, partCount);
            var end = Math.Max(firstBlock + 1, earliestStarts[part + 1]);
            while (end < blockCount - remainingParts
                && ByteCount(firstBlock, end + 1) <= limit
                && Math.Abs(ByteCount(firstBlock, end + 1) - target) < Math.Abs(ByteCount(firstBlock, end) - target))
            {
                end++;
            }

            parts.Add(markdown[boundaries[firstBlock].Index..boundaries[end].Index]);
            firstBlock = end;
        }

        return parts;

        int ByteCount(int start, int end) => boundaries[end].Bytes - boundaries[start].Bytes;

        int CountParts(int headerPartCount)
        {
            var part = 0;
            var block = 0;
            while (block < blockCount)
            {
                var limit = getBodyLimit(++part, headerPartCount);
                if (ByteCount(block, block + 1) > limit)
                {
                    return 0;
                }

                var end = block + 1;
                while (end < blockCount && ByteCount(block, end + 1) <= limit)
                {
                    end++;
                }

                block = end;
            }

            return part;
        }
    }

    private static List<(int Index, int Bytes)> FindBoundaries(string markdown)
    {
        var boundaries = new List<(int Index, int Bytes)> { (0, 0) };
        Block? previous = null;
        foreach (var block in Markdown.Parse(markdown, Pipeline))
        {
            if (previous is not null and not HeadingBlock and not ThematicBreakBlock)
            {
                // Include indentation in the next part. It can be significant for Markdown.
                var lineStart = block.Span.Start == 0
                    ? 0
                    : markdown.LastIndexOfAny(['\r', '\n'], block.Span.Start - 1) + 1;
                AddBoundary(lineStart);
            }

            previous = block;
        }

        AddBoundary(markdown.Length);
        return boundaries;

        void AddBoundary(int index)
        {
            var last = boundaries[^1];
            if (index > last.Index)
            {
                var bytes = Encoding.UTF8.GetByteCount(markdown.AsSpan(last.Index, index - last.Index));
                boundaries.Add((index, last.Bytes + bytes));
            }
        }
    }
}
