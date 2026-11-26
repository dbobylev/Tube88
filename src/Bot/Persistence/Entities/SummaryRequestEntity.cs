namespace Bot.Persistence.Entities;

public sealed class SummaryRequestEntity
{
    public Guid Id { get; set; }
    public string TelegramUserId { get; set; } = string.Empty;
    public long TelegramChatId { get; set; }
    public int? TelegramSourceMessageId { get; set; }
    public int? TelegramAckMessageId { get; set; }
    public string VideoUrl { get; set; } = string.Empty;
    public string VideoId { get; set; } = string.Empty;
    public string? VideoTitle { get; set; }
    public string? ChannelTitle { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }
    public string TraceId { get; set; } = string.Empty;
    public int RetryCount { get; set; }
    public DateTime? NextRetryAt { get; set; }
    public string? LastModelError { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public SummaryContentEntity? SummaryContent { get; set; }
    public ICollection<RequestEventEntity> RequestEvents { get; set; } = new List<RequestEventEntity>();
    public ICollection<TraceLogEntity> TraceLogs { get; set; } = new List<TraceLogEntity>();
}
