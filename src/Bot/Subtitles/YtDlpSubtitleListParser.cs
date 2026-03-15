using System.Text.RegularExpressions;

namespace Bot.Subtitles;

public static partial class YtDlpSubtitleListParser
{
    public static YtDlpSubtitleSelection? SelectOriginalSubtitle(string? toolOutput)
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

        var candidates = SelectCandidatePool(tracks);
        YtDlpSubtitleTrack? selected = null;
        foreach (var candidate in candidates)
        {
            if (selected is null || Compare(candidate, selected) > 0)
            {
                selected = candidate;
            }
        }

        return selected is null
            ? null
            : new YtDlpSubtitleSelection(selected.Selector, selected.BaseLanguage);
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

    private static int Compare(YtDlpSubtitleTrack left, YtDlpSubtitleTrack right)
    {
        var sectionComparison = GetSectionPriority(left.Section).CompareTo(GetSectionPriority(right.Section));
        if (sectionComparison != 0)
        {
            return sectionComparison;
        }

        var markerComparison = GetOriginalMarkerPriority(left).CompareTo(GetOriginalMarkerPriority(right));
        if (markerComparison != 0)
        {
            return markerComparison;
        }

        return right.Index.CompareTo(left.Index);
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

    private static IEnumerable<YtDlpSubtitleTrack> SelectCandidatePool(IReadOnlyList<YtDlpSubtitleTrack> tracks)
    {
        if (tracks.Any(static track => track.Section == YtDlpSubtitleSection.AutomaticCaptions))
        {
            return tracks.Where(static track =>
                track.Section == YtDlpSubtitleSection.AutomaticCaptions && track.IsOriginal);
        }

        if (tracks.Any(static track => track.Section == YtDlpSubtitleSection.Unknown))
        {
            return tracks.Where(static track =>
                track.Section == YtDlpSubtitleSection.Unknown && track.IsOriginal);
        }

        return [];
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

public sealed record YtDlpSubtitleSelection(string Selector, string BaseLanguage);
