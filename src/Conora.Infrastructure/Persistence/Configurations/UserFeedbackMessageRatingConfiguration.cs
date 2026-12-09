using Conora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Conora.Infrastructure.Persistence.Configurations;

public class UserFeedbackMessageRatingConfiguration : IEntityTypeConfiguration<UserFeedbackMessageRating>
{
    public void Configure(EntityTypeBuilder<UserFeedbackMessageRating> builder)
    {
        builder.ToTable("user_feedback_message_ratings");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.UsuarioId).IsRequired();
        builder.Property(e => e.MessageId).IsRequired();
        builder.Property(e => e.Nota).IsRequired();
        builder.HasIndex(e => new { e.MessageId, e.UsuarioId })
            .IsUnique()
            .HasFilter("\"DeletedAt\" IS NULL")
            .HasDatabaseName("IX_user_feedback_message_ratings_Message_User");
    }
}
