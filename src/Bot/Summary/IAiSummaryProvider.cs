namespace Bot.Summary;

public interface IAiSummaryProvider
{
    Task<SummaryResult> GenerateSummaryAsync(
        string subtitleText,
        string? language,
        string traceId,
        CancellationToken cancellationToken);
}
