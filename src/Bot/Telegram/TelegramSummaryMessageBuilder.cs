using System.Text;
using Bot.Summary;
using Microsoft.Extensions.Options;

namespace Bot.Telegram;

public sealed class TelegramSummaryMessageBuilder : ITelegramSummaryMessageBuilder
{
    private const int MaxMessageLength = 3500;
    private const int MaxRichMessageLength = 32_768;
    private const string EmptySummary = "Саммари пустое.";
    private const string MarkdownV2SpecialCharacters = "\\_*[]()`~>#+-=|{}.!";
    private const string RichTitleSpecialCharacters = MarkdownV2SpecialCharacters + "<&";

    private readonly ITelegramMarkdownFormatter _formatter;
    private readonly IOptions<OllamaOptions> _ollamaOptions;

    public TelegramSummaryMessageBuilder(
        ITelegramMarkdownFormatter formatter,
        IOptions<OllamaOptions> ollamaOptions)
    {
        _formatter = formatter;
        _ollamaOptions = ollamaOptions;
    }

    public TelegramOutgoingMessage? TryBuildRichMessage(string videoTitle, string summaryText)
    {
        var escapedTitle = new StringBuilder();
        foreach (var character in TelegramVideoTitle.FormatLine(videoTitle))
        {
            if (RichTitleSpecialCharacters.Contains(character))
            {
                escapedTitle.Append("&#").Append((int)character).Append(';');
            }
            else
            {
                escapedTitle.Append(character);
            }
        }

        var markdown = $"<details><summary>{escapedTitle} · раскрыть</summary>\n\n{NormalizeSummary(summaryText)}\n\n</details>";
        return markdown.EnumerateRunes().Count() <= MaxRichMessageLength
            ? TelegramOutgoingMessage.RichMarkdown(markdown)
            : null;
    }

    public async Task<IReadOnlyList<TelegramOutgoingMessage>> BuildMessagesAsync(
        string videoTitle,
        string summaryText,
        CancellationToken cancellationToken)
    {
        var normalizedSummary = NormalizeSummary(summaryText);
        var escapedTitle = new StringBuilder();
        foreach (var character in TelegramVideoTitle.FormatLine(videoTitle))
        {
            if (MarkdownV2SpecialCharacters.Contains(character))
            {
                escapedTitle.Append('\\');
            }

            escapedTitle.Append(character);
        }

        var title = escapedTitle.ToString();
        var maxChunkLength = MaxMessageLength - BuildHeader(title, 0, 2).Length;

        while (maxChunkLength > 0)
        {
            var chunks = await _formatter.FormatAsync(normalizedSummary, maxChunkLength, cancellationToken);
            var messages = new List<TelegramOutgoingMessage>(chunks.Count);
            var maxOverflow = 0;

            for (var index = 0; index < chunks.Count; index++)
            {
                var header = BuildHeader(title, index, chunks.Count);
                var text = header + chunks[index];
                var overflow = text.Length - MaxMessageLength;

                if (overflow > 0)
                {
                    maxOverflow = Math.Max(maxOverflow, overflow);
                    continue;
                }

                messages.Add(TelegramOutgoingMessage.MarkdownV2(text));
            }

            if (maxOverflow == 0)
            {
                return messages;
            }

            maxChunkLength -= maxOverflow;
        }

        throw new TelegramMarkdownFormattingException(
            $"Formatted Telegram message exceeded the {MaxMessageLength}-character limit.");
    }

    private string NormalizeSummary(string summaryText)
    {
        var normalized = summaryText?.Trim() ?? string.Empty;
        if (_ollamaOptions.Value.StripThinkingFromTelegram)
        {
            normalized = SummaryThinking.Strip(normalized);
        }

        return normalized.Length == 0 ? EmptySummary : normalized;
    }

    private static string BuildHeader(string title, int index, int totalCount)
    {
        var part = totalCount > 1 ? $" · {index + 1}/{totalCount}" : string.Empty;
        return $"*{title}{part}*\n\n";
    }
}
