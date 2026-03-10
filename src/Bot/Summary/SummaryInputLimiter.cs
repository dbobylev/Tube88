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
}
