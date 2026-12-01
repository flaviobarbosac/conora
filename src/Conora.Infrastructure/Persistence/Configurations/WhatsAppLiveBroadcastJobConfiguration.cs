using Conora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Conora.Infrastructure.Persistence.Configurations;

public class WhatsAppLiveBroadcastJobConfiguration : IEntityTypeConfiguration<WhatsAppLiveBroadcastJob>
{
    public void Configure(EntityTypeBuilder<WhatsAppLiveBroadcastJob> builder)
    {
        builder.ToTable("whatsapp_live_broadcast_jobs");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.TemplatesJson).IsRequired().HasColumnType("text");
        builder.Property(e => e.UserIdsJson).IsRequired().HasColumnType("text");
        builder.Property(e => e.AccessGroupsJson).IsRequired().HasColumnType("text");
        builder.Property(e => e.EventName).IsRequired().HasMaxLength(200);
        builder.Property(e => e.EventDate).IsRequired().HasMaxLength(40);
        builder.Property(e => e.EventTime).IsRequired().HasMaxLength(40);
        builder.Property(e => e.LiveUrl).IsRequired().HasMaxLength(500);
        builder.Property(e => e.ScheduledAtUtc).IsRequired();
        builder.Property(e => e.Status).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Targeted).IsRequired();
        builder.Property(e => e.Sent).IsRequired();
        builder.Property(e => e.Skipped).IsRequired();
        builder.Property(e => e.Failed).IsRequired();
        builder.Property(e => e.Detail).HasMaxLength(500);
        builder.Property(e => e.ProcessedAtUtc);
        builder.Property(e => e.Version).IsRequired();
        builder.Property(e => e.CreatedAt).IsRequired();
        builder.Property(e => e.UpdatedAt).IsRequired();
        builder.Property(e => e.DeletedAt);

        builder.HasIndex(e => new { e.Status, e.ScheduledAtUtc })
            .HasDatabaseName("IX_whatsapp_live_jobs_Status_Scheduled");
    }
}
