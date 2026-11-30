using Conora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Conora.Infrastructure.Persistence.Configurations;

public class MonthResultAnchorConfiguration : IEntityTypeConfiguration<MonthResultAnchor>
{
    public void Configure(EntityTypeBuilder<MonthResultAnchor> builder)
    {
        builder.ToTable("month_result_anchors");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.UsuarioId).IsRequired();
        builder.Property(e => e.CompetenceYm).IsRequired().HasMaxLength(7);
        builder.Property(e => e.Scope).HasConversion<string>().HasMaxLength(16);
        builder.Property(e => e.Amount).HasPrecision(18, 2);
        builder.HasIndex(e => new { e.UsuarioId, e.Scope, e.CompetenceYm })
            .IsUnique()
            .HasFilter("\"DeletedAt\" IS NULL")
            .HasDatabaseName("IX_month_result_anchors_Usuario_Scope_Competence");
    }
}
