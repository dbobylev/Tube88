namespace Bot.Persistence.Entities;

public sealed class SummaryContentEntity
{
    public Guid Id { get; set; }
    public Guid RequestId { get; set; }
    public string SubtitleText { get; set; } = string.Empty;
    public string SummaryText { get; set; } = string.Empty;
    public string? Language { get; set; }
    public string SubtitleSource { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public SummaryRequestEntity Request { get; set; } = null!;
}
