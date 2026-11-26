using System.Text.RegularExpressions;

namespace Bot.Summary;

internal static class SummaryThinking
{
    private static readonly Regex EndMarker = new("</think>|<think/>");

    public static string Strip(string text)
    {
        var marker = EndMarker.Match(text);
        return marker.Success ? text[(marker.Index + marker.Length)..].TrimStart() : text;
    }
}
