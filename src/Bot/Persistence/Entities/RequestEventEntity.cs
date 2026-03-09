namespace Bot.Persistence.Entities;

public sealed class RequestEventEntity
{
    public Guid Id { get; set; }
    public Guid RequestId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public string PayloadJson { get; set; } = "{}";
    public string TraceId { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }

    public SummaryRequestEntity Request { get; set; } = null!;
}
