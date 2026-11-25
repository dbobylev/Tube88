using System.Text.RegularExpressions;
using Bot.Summary;
using Microsoft.Extensions.Options;

namespace Bot.Telegram;

public sealed class TelegramSummaryMessageBuilder : ITelegramSummaryMessageBuilder
{
    private const int MaxMessageLength = 3500;
    private const string EmptySummary = "Саммари пустое.";
    private const string ContinuationHeaderTemplate = "*Продолжение саммари 999/999*\nRequestId: `00000000-0000-0000-0000-000000000000`\n\n";
    private static readonly Regex ThinkingEndMarker = new("</think>|<think/>");

    private readonly ITelegramMarkdownFormatter _formatter;
    private readonly IOptions<OllamaOptions> _ollamaOptions;

    public TelegramSummaryMessageBuilder(
        ITelegramMarkdownFormatter formatter,
        IOptions<OllamaOptions> ollamaOptions)
    {
        _formatter = formatter;
        _ollamaOptions = ollamaOptions;
    }

    public async Task<IReadOnlyList<TelegramOutgoingMessage>> BuildMessagesAsync(
        Guid requestId,
        string summaryText,
        CancellationToken cancellationToken)
    {
        var normalizedSummary = summaryText?.Trim() ?? string.Empty;
        if (_ollamaOptions.Value.StripThinkingFromTelegram
            && ThinkingEndMarker.Match(normalizedSummary) is { Success: true } marker)
        {
            normalizedSummary = normalizedSummary[(marker.Index + marker.Length)..].TrimStart();
        }

        if (normalizedSummary.Length == 0)
        {
            normalizedSummary = EmptySummary;
        }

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

    private static string BuildHeader(Guid requestId, int index, int totalCount)
    {
        return index == 0
            ? $"*Саммари готово*\nRequestId: `{requestId}`\n\n"
            : $"*Продолжение саммари {index + 1}/{totalCount}*\nRequestId: `{requestId}`\n\n";
    }
}
