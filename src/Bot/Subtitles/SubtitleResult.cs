namespace Bot.Subtitles;

public sealed record SubtitleResult(
    string Text,
    string? Language,
    string Source,
    string? RawXml);
