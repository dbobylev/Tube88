using System.Text;
using Bot.Summary;
using Microsoft.Extensions.Options;

namespace Bot.Telegram;

public sealed class TelegramSummaryMessageBuilder : ITelegramSummaryMessageBuilder
{
    private const int MaxMessageLength = 3500;
    private const int MaxRichMessageBytes = 32_768;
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

    public IReadOnlyList<TelegramRichSummaryPart> BuildRichMessages(
        string videoTitle, string videoUrl, string? channelTitle, string summaryText)
    {
        var title = EscapeRichMarkdown(TelegramVideoTitle.FormatLine(videoTitle));
        var channelLine = string.IsNullOrWhiteSpace(channelTitle)
            ? string.Empty
            : $"**Канал**: {EscapeRichMarkdown(TelegramVideoTitle.FormatLine(channelTitle))}  \n";
        var metadata = $"{channelLine}**Ссылка**: <{videoUrl}>\n\n";
        var summary = NormalizeSummary(summaryText);
        var single = BuildPart(summary, 1, 1);
        if (Encoding.UTF8.GetByteCount(single.Message.Text) <= MaxRichMessageBytes)
        {
            return [single];
        }

        var parts = RichMarkdownSplitter.Split(summary, GetBodyLimit);
        return parts.Select((part, index) => BuildPart(part, index + 1, parts.Count)).ToArray();

        int GetBodyLimit(int partNumber, int partCount)
            => MaxRichMessageBytes - Encoding.UTF8.GetByteCount(BuildMarkdown(string.Empty, partNumber, partCount));

        TelegramRichSummaryPart BuildPart(string body, int partNumber, int partCount)
            => new(TelegramOutgoingMessage.RichMarkdown(BuildMarkdown(body, partNumber, partCount)), body);

        string BuildMarkdown(string body, int partNumber, int partCount)
        {
            var number = partCount > 1 ? FormattableString.Invariant($" · {partNumber}/{partCount}") : string.Empty;
            return $"<details><summary>{title}{number}</summary>\n\n{metadata}{body}\n\n</details>";
        }
    }

    public async Task<IReadOnlyList<TelegramOutgoingMessage>> BuildMessagesAsync(
        string videoTitle,
        string videoUrl,
        string? channelTitle,
        string summaryText,
        CancellationToken cancellationToken)
    {
        var normalizedSummary = NormalizeSummary(summaryText);
        var title = EscapeMarkdownV2(TelegramVideoTitle.FormatLine(videoTitle));
        var channelLine = string.IsNullOrWhiteSpace(channelTitle)
            ? string.Empty
            : $"*Канал*: {EscapeMarkdownV2(TelegramVideoTitle.FormatLine(channelTitle))}\n";
        var metadata = $"{channelLine}*Ссылка*: [{EscapeMarkdownV2(videoUrl)}]({videoUrl})\n\n";
        var maxChunkLength = MaxMessageLength - BuildHeader(title, 0, 2).Length - metadata.Length;

        while (maxChunkLength > 0)
        {
            var chunks = await _formatter.FormatAsync(normalizedSummary, maxChunkLength, cancellationToken);
            var messages = new List<TelegramOutgoingMessage>(chunks.Count);
            var maxOverflow = 0;

            for (var index = 0; index < chunks.Count; index++)
            {
                var header = BuildHeader(title, index, chunks.Count);
                var text = header + (index == 0 ? metadata : string.Empty) + chunks[index];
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

    private static string EscapeMarkdownV2(string text)
    {
        var escaped = new StringBuilder();
        foreach (var character in text)
        {
            if (MarkdownV2SpecialCharacters.Contains(character))
            {
                escaped.Append('\\');
            }

            escaped.Append(character);
        }

        return escaped.ToString();
    }

    private static string EscapeRichMarkdown(string text)
    {
        var escaped = new StringBuilder();
        foreach (var character in text)
        {
            if (RichTitleSpecialCharacters.Contains(character))
            {
                escaped.Append("&#").Append((int)character).Append(';');
            }
            else
            {
                escaped.Append(character);
            }
        }

        return escaped.ToString();
    }
}
