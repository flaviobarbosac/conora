using Conora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Conora.Infrastructure.Persistence.Configurations;

public class EngagementDispatchConfiguration : IEntityTypeConfiguration<EngagementDispatch>
{
    public void Configure(EntityTypeBuilder<EngagementDispatch> builder)
    {
        builder.ToTable("engagement_dispatches");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.UsuarioId).IsRequired();
        builder.Property(e => e.Kind).IsRequired().HasConversion<int>();
        builder.Property(e => e.VariantKey).IsRequired().HasMaxLength(80);
        builder.Property(e => e.JourneyStep).HasMaxLength(32);
        builder.Property(e => e.SentAtUtc).IsRequired();
        builder.Property(e => e.Channel).IsRequired().HasMaxLength(16);
        builder.Property(e => e.Action).HasMaxLength(40);
        builder.Property(e => e.ActionAtUtc);
        builder.HasIndex(e => new { e.UsuarioId, e.SentAtUtc });
        builder.HasIndex(e => new { e.UsuarioId, e.Kind, e.SentAtUtc });
    }
}
