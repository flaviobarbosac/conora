using Conora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Conora.Infrastructure.Persistence.Configurations;

public class WhatsAppInboundWindowConfiguration : IEntityTypeConfiguration<WhatsAppInboundWindow>
{
    public void Configure(EntityTypeBuilder<WhatsAppInboundWindow> builder)
    {
        builder.ToTable("whatsapp_inbound_windows");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.UsuarioId).IsRequired();
        builder.Property(e => e.PhoneE164).IsRequired().HasMaxLength(20);
        builder.Property(e => e.ReceivedAtUtc).IsRequired();
        builder.Property(e => e.ExpiresAtUtc).IsRequired();
        builder.HasIndex(e => e.UsuarioId)
            .IsUnique()
            .HasDatabaseName("IX_whatsapp_inbound_windows_Usuario");
        builder.HasIndex(e => e.ExpiresAtUtc)
            .HasDatabaseName("IX_whatsapp_inbound_windows_Expires");
    }
}
