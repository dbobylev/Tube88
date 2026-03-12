using System.Text;

namespace Bot.Telegram;

public static class TelegramMarkdown
{
    public static string EscapeMarkdownV2(string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);

        var builder = new StringBuilder(text.Length);

        foreach (var character in text)
        {
            if (RequiresEscape(character))
            {
                builder.Append('\\');
            }

            builder.Append(character);
        }

        return builder.ToString();
    }

    private static bool RequiresEscape(char character)
    {
        return character switch
        {
            '\\' or '_' or '*' or '[' or ']' or '(' or ')' or '~' or '`' or '>' or '#' or '+' or '-' or '=' or '|' or '{' or '}' or '.' or '!' => true,
            _ => false
        };
    }
}
