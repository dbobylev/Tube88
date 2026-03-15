namespace Bot.Summary;

public sealed record SummaryResult(
    string SummaryText,
    string Model,
    string Provider,
    string? PromptVersion);
