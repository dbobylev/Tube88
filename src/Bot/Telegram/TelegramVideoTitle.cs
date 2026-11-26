using System.Text;

namespace Bot.Telegram;

internal static class TelegramVideoTitle
{
    private const int MaxLength = 200;

    public static string FormatLine(string title)
    {
        var line = new StringBuilder();
        var length = 0;
        var pendingSpace = false;

        foreach (var rune in title.EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(rune) || Rune.IsControl(rune))
            {
                pendingSpace = length > 0;
                continue;
            }

            if (pendingSpace)
            {
                line.Append(' ');
                length++;
                pendingSpace = false;
            }

            if (length >= MaxLength)
            {
                return string.Concat(line.ToString().EnumerateRunes().Take(MaxLength - 1)).TrimEnd() + "…";
            }

            line.Append(rune.ToString());
            length++;
        }

        return line.ToString();
    }
}
