using Conora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Conora.Infrastructure.Persistence.Configurations;

public class UserFeedbackMessageConfiguration : IEntityTypeConfiguration<UserFeedbackMessage>
{
    public void Configure(EntityTypeBuilder<UserFeedbackMessage> builder)
    {
        builder.ToTable("user_feedback_messages");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.UsuarioId).IsRequired();
        builder.Property(e => e.UserFeedbackId).IsRequired();
        builder.Property(e => e.Autor).IsRequired().HasConversion<int>();
        builder.Property(e => e.Texto).IsRequired().HasMaxLength(2000);
        builder.Property(e => e.AutorNome).IsRequired().HasMaxLength(200);
        builder.Property(e => e.LidoPorUsuarioNome).HasMaxLength(200);
        builder.HasIndex(e => new { e.UserFeedbackId, e.CreatedAt });
        builder.HasMany(e => e.Ratings)
            .WithOne()
            .HasForeignKey(r => r.MessageId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
