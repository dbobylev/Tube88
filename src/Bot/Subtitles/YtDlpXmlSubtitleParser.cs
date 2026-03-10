using System.Net;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Bot.Subtitles;

public static partial class YtDlpXmlSubtitleParser
{
    public static SubtitleParseResult Parse(string rawXml)
    {
        if (string.IsNullOrWhiteSpace(rawXml))
        {
            throw new SubtitleProviderException(SubtitleErrorCode.NoSubtitles, "Subtitle XML is empty.");
        }

        XDocument document;
        try
        {
            document = XDocument.Parse(rawXml, LoadOptions.None);
        }
        catch (Exception ex)
        {
            throw new SubtitleProviderException(
                SubtitleErrorCode.ExternalToolFailed,
                "Failed to parse subtitle XML.",
                ex);
        }

        var lines = document
            .Descendants()
            .Where(static x => x.Name.LocalName is "text" or "p")
            .Select(static x => NormalizeLine(x.Value))
            .Where(static x => !string.IsNullOrWhiteSpace(x))
            .ToArray();

        if (lines.Length == 0)
        {
            throw new SubtitleProviderException(
                SubtitleErrorCode.NoSubtitles,
                "Subtitle XML does not contain narrative text.");
        }

        var language = document.Root?.Attribute("lang")?.Value
            ?? document.Root?.Attribute("lang_code")?.Value;

        return new SubtitleParseResult(string.Join(Environment.NewLine, lines), language);
    }

    private static string NormalizeLine(string value)
    {
        var decoded = WebUtility.HtmlDecode(value);
        var withoutTags = XmlLikeTagRegex().Replace(decoded, " ");
        return WhitespaceRegex().Replace(withoutTags, " ").Trim();
    }

    [GeneratedRegex("<[^>]+>", RegexOptions.Compiled)]
    private static partial Regex XmlLikeTagRegex();

    [GeneratedRegex("\\s+", RegexOptions.Compiled)]
    private static partial Regex WhitespaceRegex();
}
