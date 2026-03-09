namespace Bot.Persistence.Entities;

public sealed class TraceLogEntity
{
    public long Id { get; set; }
    public string TraceId { get; set; } = string.Empty;
    public Guid? RequestId { get; set; }
    public string Level { get; set; } = string.Empty;
    public string Component { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? DetailsJson { get; set; }
    public DateTime CreatedAt { get; set; }

    public SummaryRequestEntity? Request { get; set; }
}
