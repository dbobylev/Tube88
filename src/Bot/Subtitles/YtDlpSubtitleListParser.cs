using System.Text.RegularExpressions;

namespace Bot.Subtitles;

public static partial class YtDlpSubtitleListParser
{
    public static YtDlpSubtitleSelection? SelectBestSubtitle(string? toolOutput)
    {
        if (string.IsNullOrWhiteSpace(toolOutput))
        {
            return null;
        }

        var tracks = new List<YtDlpSubtitleTrack>();
        var section = YtDlpSubtitleSection.Unknown;
        var index = 0;

        foreach (var rawLine in toolOutput.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            if (TryGetSection(line, out var nextSection))
            {
                section = nextSection;
                continue;
            }

            if (!TryParseTrack(line, section, index, out var track))
            {
                continue;
            }

            tracks.Add(track);
            index++;
        }

        var selected = SelectOriginalTrack(tracks)
            ?? SelectFallbackTrack(tracks);

        return selected is null
            ? null
            : new YtDlpSubtitleSelection(
                selected.Selector,
                selected.BaseLanguage,
                selected.Section == YtDlpSubtitleSection.Subtitles ? "manual" : "auto");
    }

    private static bool TryParseTrack(
        string line,
        YtDlpSubtitleSection section,
        int index,
        out YtDlpSubtitleTrack track)
    {
        track = null!;

        if (line.StartsWith("[", StringComparison.Ordinal)
            || line.StartsWith("Language", StringComparison.OrdinalIgnoreCase)
            || line.All(static c => char.IsPunctuation(c)))
        {
            return false;
        }

        var columns = ColumnSeparatorRegex()
            .Split(line)
            .Where(static value => !string.IsNullOrWhiteSpace(value))
            .ToArray();

        if (columns.Length < 2)
        {
            return false;
        }

        var selector = columns[0].Trim();
        if (string.IsNullOrWhiteSpace(selector) || selector.Contains(' '))
        {
            return false;
        }

        var description = columns[1].Trim();
        var hasOrigSuffix = selector.EndsWith("-orig", StringComparison.OrdinalIgnoreCase);
        var isOriginal = hasOrigSuffix || description.Contains("original", StringComparison.OrdinalIgnoreCase);

        track = new YtDlpSubtitleTrack(
            Selector: selector,
            BaseLanguage: ResolveBaseLanguage(selector),
            Description: description,
            Section: section,
            IsOriginal: isOriginal,
            HasOrigSuffix: hasOrigSuffix,
            Index: index);

        return true;
    }

    private static string ResolveBaseLanguage(string selector)
    {
        return selector.EndsWith("-orig", StringComparison.OrdinalIgnoreCase)
            ? selector[..^"-orig".Length]
            : selector;
    }

    private static YtDlpSubtitleTrack? SelectOriginalTrack(IReadOnlyList<YtDlpSubtitleTrack> tracks)
    {
        return tracks
            .Where(static track =>
                track.IsOriginal
                && track.Section is YtDlpSubtitleSection.AutomaticCaptions or YtDlpSubtitleSection.Unknown)
            .OrderByDescending(static track => GetSectionPriority(track.Section))
            .ThenByDescending(static track => GetOriginalMarkerPriority(track))
            .ThenBy(static track => track.Index)
            .FirstOrDefault();
    }

    private static YtDlpSubtitleTrack? SelectFallbackTrack(IReadOnlyList<YtDlpSubtitleTrack> tracks)
    {
        var fallbackPool = tracks.Any(static track => track.Section == YtDlpSubtitleSection.Subtitles)
            ? tracks.Where(static track => track.Section == YtDlpSubtitleSection.Subtitles)
            : tracks.Where(static track =>
                track.Section is YtDlpSubtitleSection.AutomaticCaptions or YtDlpSubtitleSection.Unknown);

        return fallbackPool
            .OrderByDescending(static track => GetLanguagePriority(track.Selector))
            .ThenBy(static track => track.Index)
            .FirstOrDefault();
    }

    private static int GetLanguagePriority(string selector)
    {
        if (selector.StartsWith("ru", StringComparison.OrdinalIgnoreCase))
        {
            return 3;
        }

        if (selector.StartsWith("en", StringComparison.OrdinalIgnoreCase))
        {
            return 2;
        }

        return 1;
    }

    private static int GetSectionPriority(YtDlpSubtitleSection section)
    {
        return section switch
        {
            YtDlpSubtitleSection.AutomaticCaptions => 3,
            YtDlpSubtitleSection.Unknown => 2,
            YtDlpSubtitleSection.Subtitles => 1,
            _ => 0
        };
    }

    private static int GetOriginalMarkerPriority(YtDlpSubtitleTrack track)
    {
        return track.HasOrigSuffix ? 2 : 1;
    }

    private static bool TryGetSection(string line, out YtDlpSubtitleSection section)
    {
        if (line.Contains("Available automatic captions", StringComparison.OrdinalIgnoreCase))
        {
            section = YtDlpSubtitleSection.AutomaticCaptions;
            return true;
        }

        if (line.Contains("Available subtitles", StringComparison.OrdinalIgnoreCase))
        {
            section = YtDlpSubtitleSection.Subtitles;
            return true;
        }

        section = YtDlpSubtitleSection.Unknown;
        return false;
    }

    [GeneratedRegex("\\s{2,}", RegexOptions.Compiled)]
    private static partial Regex ColumnSeparatorRegex();

    private enum YtDlpSubtitleSection
    {
        Unknown,
        Subtitles,
        AutomaticCaptions
    }

    private sealed record YtDlpSubtitleTrack(
        string Selector,
        string BaseLanguage,
        string Description,
        YtDlpSubtitleSection Section,
        bool IsOriginal,
        bool HasOrigSuffix,
        int Index);
}

public sealed record YtDlpSubtitleSelection(string Selector, string BaseLanguage, string Source);
