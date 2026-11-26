using System.Text;

namespace Bot.Summary;

public static class SummaryInputLimiter
{
    public static string LimitUtf8(string input, int maxBytes, out bool truncated)
    {
        if (input is null)
        {
            throw new ArgumentNullException(nameof(input));
        }

        if (maxBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxBytes), "Max bytes must be greater than zero.");
        }

        if (Encoding.UTF8.GetByteCount(input) <= maxBytes)
        {
            truncated = false;
            return input;
        }

        var low = 0;
        var high = input.Length;
        while (low < high)
        {
            var mid = (low + high + 1) / 2;
            var candidateBytes = Encoding.UTF8.GetByteCount(input.AsSpan(0, mid));
            if (candidateBytes <= maxBytes)
            {
                low = mid;
            }
            else
            {
                high = mid - 1;
            }
        }

        var result = input[..low];
        if (result.Length > 0 && char.IsHighSurrogate(result[^1]))
        {
            result = result[..^1];
        }

        truncated = true;
        return result;
    }

    public static IReadOnlyList<string> SplitUtf8(string input, int maxBytes)
    {
        if (input is null)
        {
            throw new ArgumentNullException(nameof(input));
        }

        if (maxBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxBytes), "Max bytes must be greater than zero.");
        }

        if (input.Length == 0)
        {
            return [];
        }

        var totalBytes = Encoding.UTF8.GetByteCount(input);
        if (totalBytes <= maxBytes)
        {
            var normalized = input.Trim();
            return string.IsNullOrWhiteSpace(normalized) ? [] : [normalized];
        }

        var chunks = new List<string>();
        var start = 0;

        while (start < input.Length)
        {
            start = SkipLeadingWhitespace(input, start);
            if (start >= input.Length)
            {
                break;
            }

            var remainingBytes = Encoding.UTF8.GetByteCount(input.AsSpan(start));
            if (remainingBytes <= maxBytes)
            {
                var lastChunk = input[start..].Trim();
                if (!string.IsNullOrWhiteSpace(lastChunk))
                {
                    chunks.Add(lastChunk);
                }

                break;
            }

            var maxEnd = FindMaxEndIndex(input, start, maxBytes);
            if (maxEnd <= start)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxBytes),
                    "Max bytes is too small to fit the next character.");
            }

            var end = FindPreferredBreakIndex(input, start, maxEnd, maxBytes, remainingBytes);
            if (end <= start)
            {
                end = maxEnd;
            }

            var chunk = input[start..end].Trim();
            if (!string.IsNullOrWhiteSpace(chunk))
            {
                chunks.Add(chunk);
            }

            start = end;
        }

        return chunks;
    }

    internal static int FindMidpointBoundary(string text)
    {
        var midpoint = text.Length / 2;
        var radius = Math.Min(1024, text.Length / 8);
        var boundary = midpoint;
        var bestPriority = 0;
        for (var index = Math.Max(1, midpoint - radius); index <= Math.Min(text.Length - 1, midpoint + radius); index++)
        {
            if (TryGetBreakPriority(text, index - 1, out var priority)
                && (priority > bestPriority
                    || (priority == bestPriority && Math.Abs(index - midpoint) < Math.Abs(boundary - midpoint))))
            {
                boundary = index;
                bestPriority = priority;
            }
        }

        if (boundary > 0 && char.IsHighSurrogate(text[boundary - 1]) && char.IsLowSurrogate(text[boundary]))
        {
            boundary--;
        }

        if (boundary == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(text), "The budget is too small to fit one character.");
        }

        return boundary;
    }

    private static int FindMaxEndIndex(string input, int start, int maxBytes)
    {
        var low = start;
        var high = input.Length;

        while (low < high)
        {
            var mid = (low + high + 1) / 2;
            var candidateBytes = Encoding.UTF8.GetByteCount(input.AsSpan(start, mid - start));
            if (candidateBytes <= maxBytes)
            {
                low = mid;
            }
            else
            {
                high = mid - 1;
            }
        }

        if (low > start && char.IsHighSurrogate(input[low - 1]))
        {
            low--;
        }

        return low;
    }

    private static int FindPreferredBreakIndex(
        string input,
        int start,
        int maxEnd,
        int maxBytes,
        int remainingBytes)
    {
        var candidates = new List<(int End, int Priority, int ChunkBytes, int TotalChunkCount)>();

        for (var index = start; index < maxEnd; index++)
        {
            if (!TryGetBreakPriority(input, index, out var priority))
            {
                continue;
            }

            AddCandidate(candidates, input, start, index + 1, priority, maxBytes);
        }

        AddCandidate(candidates, input, start, maxEnd, priority: 0, maxBytes);

        if (candidates.Count == 0)
        {
            return start;
        }

        var minimumChunkCount = candidates.Min(static candidate => candidate.TotalChunkCount);
        var targetBytes = Math.Max(1, (int)Math.Ceiling((double)remainingBytes / minimumChunkCount));

        return candidates
            .Where(candidate => candidate.TotalChunkCount == minimumChunkCount)
            .OrderBy(candidate => Math.Abs(candidate.ChunkBytes - targetBytes))
            .ThenByDescending(candidate => candidate.Priority)
            .ThenByDescending(candidate => candidate.End)
            .First()
            .End;
    }

    private static void AddCandidate(
        List<(int End, int Priority, int ChunkBytes, int TotalChunkCount)> candidates,
        string input,
        int start,
        int end,
        int priority,
        int maxBytes)
    {
        if (end <= start)
        {
            return;
        }

        var chunk = input[start..end].Trim();
        if (chunk.Length == 0)
        {
            return;
        }

        var nextStart = SkipLeadingWhitespace(input, end);
        var remainingBytes = nextStart >= input.Length
            ? 0
            : Encoding.UTF8.GetByteCount(input.AsSpan(nextStart));
        var totalChunkCount = 1 + (remainingBytes == 0
            ? 0
            : (int)Math.Ceiling((double)remainingBytes / maxBytes));

        candidates.Add((end, priority, Encoding.UTF8.GetByteCount(chunk), totalChunkCount));
    }

    private static bool TryGetBreakPriority(
        string input,
        int index,
        out int priority)
    {
        priority = 0;

        if (input[index] == '\n' && index > 0 && input[index - 1] == '\n')
        {
            priority = 4;
            return true;
        }

        if (input[index] == '\n')
        {
            priority = 3;
            return true;
        }

        if (IsSentenceBoundary(input, index))
        {
            priority = 2;
            return true;
        }

        if (char.IsWhiteSpace(input[index]))
        {
            priority = 1;
            return true;
        }

        return false;
    }

    private static int SkipLeadingWhitespace(string input, int start)
    {
        while (start < input.Length && char.IsWhiteSpace(input[start]))
        {
            start++;
        }

        return start;
    }

    private static bool IsSentenceBoundary(string input, int index)
    {
        if (index < 0 || index >= input.Length)
        {
            return false;
        }

        var character = input[index];
        if (character is not ('.' or '!' or '?' or ';' or ':'))
        {
            return false;
        }

        return index == input.Length - 1 || char.IsWhiteSpace(input[index + 1]);
    }
}
