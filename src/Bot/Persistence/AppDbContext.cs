using Bot.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Bot.Persistence;

public sealed class AppDbContext : DbContext
{
    public DbSet<SummaryRequestEntity> SummaryRequests => Set<SummaryRequestEntity>();
    public DbSet<SummaryContentEntity> SummaryContents => Set<SummaryContentEntity>();
    public DbSet<RequestEventEntity> RequestEvents => Set<RequestEventEntity>();
    public DbSet<TraceLogEntity> TraceLogs => Set<TraceLogEntity>();

    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SummaryRequestEntity>(entity =>
        {
            entity.ToTable("summary_requests", table =>
            {
                table.HasCheckConstraint(
                    "ck_summary_requests_status",
                    "status IN ('Pending', 'Processing', 'WaitingModel', 'Completed', 'Failed')");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TelegramUserId).HasColumnName("telegram_user_id").IsRequired();
            entity.Property(x => x.TelegramChatId).HasColumnName("telegram_chat_id").IsRequired();
            entity.Property(x => x.VideoUrl).HasColumnName("video_url").IsRequired();
            entity.Property(x => x.VideoId).HasColumnName("video_id").IsRequired();
            entity.Property(x => x.TelegramSourceMessageId).HasColumnName("telegram_source_message_id");
            entity.Property(x => x.TelegramAckMessageId).HasColumnName("telegram_ack_message_id");
            entity.Property(x => x.VideoTitle).HasColumnName("video_title");
            entity.Property(x => x.ChannelTitle).HasColumnName("channel_title");
            entity.Property(x => x.Status).HasColumnName("status").IsRequired();
            entity.Property(x => x.ErrorCode).HasColumnName("error_code");
            entity.Property(x => x.ErrorMessage).HasColumnName("error_message");
            entity.Property(x => x.TraceId).HasColumnName("trace_id").IsRequired();
            entity.Property(x => x.RetryCount).HasColumnName("retry_count");
            entity.Property(x => x.NextRetryAt).HasColumnName("next_retry_at");
            entity.Property(x => x.LastModelError).HasColumnName("last_model_error");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at");

            entity.HasIndex(x => new { x.Status, x.NextRetryAt })
                .HasDatabaseName("idx_summary_requests_status_next_retry");
        });

        modelBuilder.Entity<SummaryContentEntity>(entity =>
        {
            entity.ToTable("summary_contents");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.RequestId).HasColumnName("request_id").IsRequired();
            entity.Property(x => x.SubtitleText).HasColumnName("subtitle_text").IsRequired();
            entity.Property(x => x.SummaryText).HasColumnName("summary_text").IsRequired();
            entity.Property(x => x.Language).HasColumnName("language");
            entity.Property(x => x.SubtitleSource).HasColumnName("subtitle_source").IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at");

            entity.HasIndex(x => x.RequestId)
                .IsUnique()
                .HasDatabaseName("idx_summary_contents_request_id");

            entity.HasOne(x => x.Request)
                .WithOne(x => x.SummaryContent)
                .HasForeignKey<SummaryContentEntity>(x => x.RequestId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RequestEventEntity>(entity =>
        {
            entity.ToTable("request_events");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.RequestId).HasColumnName("request_id").IsRequired();
            entity.Property(x => x.EventType).HasColumnName("event_type").IsRequired();
            entity.Property(x => x.PayloadJson).HasColumnName("payload_json").HasColumnType("jsonb").IsRequired();
            entity.Property(x => x.TraceId).HasColumnName("trace_id").IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");

            entity.HasIndex(x => new { x.RequestId, x.CreatedAt })
                .HasDatabaseName("idx_request_events_request_id_created_at");

            entity.HasOne(x => x.Request)
                .WithMany(x => x.RequestEvents)
                .HasForeignKey(x => x.RequestId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TraceLogEntity>(entity =>
        {
            entity.ToTable("trace_logs");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TraceId).HasColumnName("trace_id").IsRequired();
            entity.Property(x => x.RequestId).HasColumnName("request_id");
            entity.Property(x => x.Level).HasColumnName("level").IsRequired();
            entity.Property(x => x.Component).HasColumnName("component").IsRequired();
            entity.Property(x => x.Message).HasColumnName("message").IsRequired();
            entity.Property(x => x.DetailsJson).HasColumnName("details_json").HasColumnType("jsonb");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");

            entity.HasIndex(x => new { x.TraceId, x.CreatedAt })
                .HasDatabaseName("idx_trace_logs_trace_id_created_at");

            entity.HasIndex(x => new { x.RequestId, x.CreatedAt })
                .HasDatabaseName("idx_trace_logs_request_id_created_at");

            entity.HasOne(x => x.Request)
                .WithMany(x => x.TraceLogs)
                .HasForeignKey(x => x.RequestId)
                .OnDelete(DeleteBehavior.SetNull);
        });
    }
}
