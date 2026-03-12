using System.Text;

namespace Bot.Summary;

public static class SummaryInputLimiter
{
    private const int PreferredBreakMinimumNumerator = 3;
    private const int PreferredBreakMinimumDenominator = 4;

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

        var chunks = new List<string>();
        var start = 0;

        while (start < input.Length)
        {
            start = SkipLeadingWhitespace(input, start);
            if (start >= input.Length)
            {
                break;
            }

            var maxEnd = FindMaxEndIndex(input, start, maxBytes);
            if (maxEnd <= start)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxBytes),
                    "Max bytes is too small to fit the next character.");
            }

            var end = FindPreferredBreakIndex(input, start, maxEnd);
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

    private static int FindPreferredBreakIndex(string input, int start, int maxEnd)
    {
        var spanLength = maxEnd - start;
        var minimumBreakIndex = start + Math.Max(
            1,
            spanLength * PreferredBreakMinimumNumerator / PreferredBreakMinimumDenominator);

        var doubleNewline = FindLastBreak(input, start, maxEnd, minimumBreakIndex, static (text, index) =>
            text[index] == '\n' && index > 0 && text[index - 1] == '\n');
        if (doubleNewline > start)
        {
            return doubleNewline;
        }

        var newline = FindLastBreak(input, start, maxEnd, minimumBreakIndex, static (text, index) =>
            text[index] == '\n');
        if (newline > start)
        {
            return newline;
        }

        var punctuation = FindLastBreak(input, start, maxEnd, minimumBreakIndex, static (text, index) =>
            IsSentenceBoundary(text, index));
        if (punctuation > start)
        {
            return punctuation;
        }

        var whitespace = FindLastBreak(input, start, maxEnd, minimumBreakIndex, static (text, index) =>
            char.IsWhiteSpace(text[index]));
        if (whitespace > start)
        {
            return whitespace;
        }

        return maxEnd;
    }

    private static int FindLastBreak(
        string input,
        int start,
        int maxEnd,
        int minimumBreakIndex,
        Func<string, int, bool> predicate)
    {
        for (var index = maxEnd - 1; index >= minimumBreakIndex; index--)
        {
            if (predicate(input, index))
            {
                return index + 1;
            }
        }

        return start;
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
