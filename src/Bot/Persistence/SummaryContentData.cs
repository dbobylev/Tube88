namespace Bot.Persistence;

public sealed record SummaryContentData(
    string SubtitleText,
    string SummaryText,
    string? Language,
    string SubtitleSource);
