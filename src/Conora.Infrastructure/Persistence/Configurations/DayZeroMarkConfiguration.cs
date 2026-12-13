using Conora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Conora.Infrastructure.Persistence.Configurations;

public class DayZeroMarkConfiguration : IEntityTypeConfiguration<DayZeroMark>
{
    public void Configure(EntityTypeBuilder<DayZeroMark> builder)
    {
        builder.ToTable("day_zero_marks");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.UsuarioId).IsRequired();
        builder.Property(e => e.LocalDate).IsRequired().HasMaxLength(10);
        builder.Property(e => e.MarkedAtUtc).IsRequired();
        builder.HasIndex(e => new { e.UsuarioId, e.LocalDate })
            .IsUnique()
            .HasFilter("\"DeletedAt\" IS NULL")
            .HasDatabaseName("IX_day_zero_marks_User_Date");
    }
}
