using Conora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Conora.Infrastructure.Persistence.Configurations;

public class LiveLeadConfiguration : IEntityTypeConfiguration<LiveLead>
{
    public void Configure(EntityTypeBuilder<LiveLead> builder)
    {
        builder.ToTable("live_leads");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.LiveSessionId).IsRequired();
        builder.Property(e => e.Kind).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Name).IsRequired().HasMaxLength(200);
        builder.Property(e => e.Email).IsRequired().HasMaxLength(200);
        builder.Property(e => e.Phone).IsRequired().HasMaxLength(40);
        builder.Property(e => e.IsConoraUser).IsRequired();
        builder.Property(e => e.UserId);
        builder.Property(e => e.Source).HasMaxLength(20);
        builder.Property(e => e.Version).IsRequired();
        builder.Property(e => e.CreatedAt).IsRequired();
        builder.Property(e => e.UpdatedAt).IsRequired();
        builder.Property(e => e.DeletedAt);

        builder.HasIndex(e => new { e.LiveSessionId, e.Kind })
            .HasDatabaseName("IX_live_leads_Session_Kind");
        builder.HasIndex(e => new { e.LiveSessionId, e.Email })
            .HasDatabaseName("IX_live_leads_Session_Email");
    }
}
