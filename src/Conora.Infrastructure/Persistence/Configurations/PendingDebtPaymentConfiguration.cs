using Conora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Conora.Infrastructure.Persistence.Configurations;

public class PendingDebtPaymentConfiguration : IEntityTypeConfiguration<PendingDebtPayment>
{
    public void Configure(EntityTypeBuilder<PendingDebtPayment> builder)
    {
        builder.ToTable("pending_debt_payments");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.UsuarioId).IsRequired();
        builder.Property(e => e.EntryId).IsRequired();
        builder.Property(e => e.PendingDebtId).IsRequired();
        builder.Property(e => e.Amount).HasPrecision(18, 2);
        builder.Property(e => e.PaidOn).IsRequired();
        builder.HasIndex(e => e.EntryId)
            .HasFilter("\"DeletedAt\" IS NULL")
            .HasDatabaseName("IX_pending_debt_payments_Entry");
        builder.HasIndex(e => e.PendingDebtId)
            .HasFilter("\"DeletedAt\" IS NULL")
            .HasDatabaseName("IX_pending_debt_payments_Debt");
    }
}
