namespace Bot.Summary;

public interface IAiSummaryProvider
{
    Task<SummaryResult> GenerateSummaryAsync(string subtitleText, string? language, CancellationToken cancellationToken);
}
