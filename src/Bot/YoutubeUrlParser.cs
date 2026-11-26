using System.Text.RegularExpressions;

namespace Bot;

public static class YoutubeUrlParser
{
    private static readonly Regex VideoIdRegex = new("^[A-Za-z0-9_-]{11}$", RegexOptions.Compiled);

    public static string BuildWatchUrl(string videoId) => $"https://www.youtube.com/watch?v={videoId}";

    public static bool TryExtractVideoId(string input, out string videoId)
    {
        videoId = string.Empty;

        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri))
        {
            return false;
        }

        var host = uri.Host.ToLowerInvariant();

        if (host is "youtu.be" or "www.youtu.be")
        {
            var segment = uri.AbsolutePath.Trim('/');
            return SetIfValid(segment, out videoId);
        }

        if (!host.EndsWith("youtube.com", StringComparison.Ordinal))
        {
            return false;
        }

        var path = uri.AbsolutePath.Trim('/');

        if (path.Equals("watch", StringComparison.OrdinalIgnoreCase))
        {
            var query = ParseQuery(uri.Query);
            if (query.TryGetValue("v", out var value))
            {
                return SetIfValid(value, out videoId);
            }

            return false;
        }

        if (path.StartsWith("shorts/", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("embed/", StringComparison.OrdinalIgnoreCase))
        {
            var id = path.Split('/', StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(1);
            return SetIfValid(id, out videoId);
        }

        return false;
    }

    private static bool SetIfValid(string? candidate, out string videoId)
    {
        videoId = string.Empty;
        if (string.IsNullOrWhiteSpace(candidate))
        {
            return false;
        }

        if (!VideoIdRegex.IsMatch(candidate))
        {
            return false;
        }

        videoId = candidate;
        return true;
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var trimmed = query.TrimStart('?');
        if (string.IsNullOrEmpty(trimmed))
        {
            return result;
        }

        foreach (var pair in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            if (parts.Length == 0 || string.IsNullOrWhiteSpace(parts[0]))
            {
                continue;
            }

            var key = Uri.UnescapeDataString(parts[0]);
            var value = parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : string.Empty;
            result[key] = value;
        }

        return result;
    }
}
