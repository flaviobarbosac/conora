using Conora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Conora.Infrastructure.Persistence.Configurations;

public class LiveAuditMessageConfiguration : IEntityTypeConfiguration<LiveAuditMessage>
{
    public void Configure(EntityTypeBuilder<LiveAuditMessage> builder)
    {
        builder.ToTable("live_audit_messages");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.LiveSessionId).IsRequired();
        builder.Property(e => e.Channel).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.RecipientName).IsRequired().HasMaxLength(200);
        builder.Property(e => e.RecipientEmail).IsRequired().HasMaxLength(200);
        builder.Property(e => e.RecipientPhone).IsRequired().HasMaxLength(40);
        builder.Property(e => e.UserId);
        builder.Property(e => e.TemplateMetaId).HasMaxLength(80);
        builder.Property(e => e.TemplateName).HasMaxLength(120);
        builder.Property(e => e.LinkSent).HasMaxLength(500);
        builder.Property(e => e.MessageContent).HasColumnType("text");
        builder.Property(e => e.ProviderMessageId).HasMaxLength(200);
        builder.Property(e => e.ScheduledAtUtc).IsRequired();
        builder.Property(e => e.Status).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.FailureReason).HasMaxLength(500);
        builder.Property(e => e.WasEmailMailboxFallback).IsRequired();
        builder.Property(e => e.Version).IsRequired();
        builder.Property(e => e.CreatedAt).IsRequired();
        builder.Property(e => e.UpdatedAt).IsRequired();
        builder.Property(e => e.DeletedAt);

        builder.HasIndex(e => new { e.LiveSessionId, e.Status, e.Channel })
            .HasDatabaseName("IX_live_audit_Session_Status_Channel");
        builder.HasIndex(e => e.ProviderMessageId)
            .HasDatabaseName("IX_live_audit_ProviderMessageId");
        builder.HasIndex(e => new { e.RecipientEmail, e.Status })
            .HasDatabaseName("IX_live_audit_Email_Status");
    }
}
