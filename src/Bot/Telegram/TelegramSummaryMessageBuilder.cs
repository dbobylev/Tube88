using System.Text;
using Bot.Summary;
using Microsoft.Extensions.Options;

namespace Bot.Telegram;

public sealed class TelegramSummaryMessageBuilder : ITelegramSummaryMessageBuilder
{
    private const int MaxMessageLength = 3500;
    private const int MaxRichMessageLength = 32_768;
    private const string EmptySummary = "Саммари пустое.";
    private const string ContinuationHeaderTemplate = "*Продолжение саммари 999/999*\nRequestId: `00000000-0000-0000-0000-000000000000`\n\n";

    private readonly ITelegramMarkdownFormatter _formatter;
    private readonly IOptions<OllamaOptions> _ollamaOptions;

    public TelegramSummaryMessageBuilder(
        ITelegramMarkdownFormatter formatter,
        IOptions<OllamaOptions> ollamaOptions)
    {
        _formatter = formatter;
        _ollamaOptions = ollamaOptions;
    }

    public TelegramOutgoingMessage? TryBuildRichMessage(Guid requestId, string summaryText)
    {
        var markdown = $"<details><summary>Саммари готово · раскрыть</summary>\n\nRequestId: `{requestId}`\n\n{NormalizeSummary(summaryText)}\n\n</details>";
        return markdown.EnumerateRunes().Count() <= MaxRichMessageLength
            ? TelegramOutgoingMessage.RichMarkdown(markdown)
            : null;
    }

    public async Task<IReadOnlyList<TelegramOutgoingMessage>> BuildMessagesAsync(
        Guid requestId,
        string summaryText,
        CancellationToken cancellationToken)
    {
        var normalizedSummary = NormalizeSummary(summaryText);
        var maxChunkLength = MaxMessageLength - ContinuationHeaderTemplate.Length;

        while (maxChunkLength > 0)
        {
            var chunks = await _formatter.FormatAsync(normalizedSummary, maxChunkLength, cancellationToken);
            var messages = new List<TelegramOutgoingMessage>(chunks.Count);
            var maxOverflow = 0;

            for (var index = 0; index < chunks.Count; index++)
            {
                var header = BuildHeader(requestId, index, chunks.Count);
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

    private static string BuildHeader(Guid requestId, int index, int totalCount)
    {
        return index == 0
            ? $"*Саммари готово*\nRequestId: `{requestId}`\n\n"
            : $"*Продолжение саммари {index + 1}/{totalCount}*\nRequestId: `{requestId}`\n\n";
    }
}
