using System.Text.Json;
using Conora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Conora.Infrastructure.Persistence.Configurations;

public class LiveSessionConfiguration : IEntityTypeConfiguration<LiveSession>
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public void Configure(EntityTypeBuilder<LiveSession> builder)
    {
        builder.ToTable("live_sessions");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.Code).IsRequired().HasMaxLength(80);
        builder.Property(e => e.Theme).IsRequired().HasMaxLength(200);
        builder.Property(e => e.Headline).IsRequired().HasMaxLength(200);
        builder.Property(e => e.Subheadline).IsRequired().HasMaxLength(280);
        builder.Property(e => e.Urgency).IsRequired().HasMaxLength(120);
        builder.Property(e => e.Guarantee).IsRequired().HasMaxLength(280);
        builder.Property(e => e.EventDate).IsRequired().HasMaxLength(40);
        builder.Property(e => e.EventTime).IsRequired().HasMaxLength(40);
        builder.Property(e => e.Script).IsRequired().HasColumnType("text");
        builder.Property(e => e.PromoPath).IsRequired().HasMaxLength(200);
        builder.Property(e => e.ExternalUrl).IsRequired().HasMaxLength(500);
        builder.Property(e => e.YoutubeUrl).IsRequired().HasMaxLength(500);
        builder.Property(e => e.Faq)
            .HasColumnType("jsonb")
            .HasConversion(
                v => JsonSerializer.Serialize(v ?? new List<LiveFaqItem>(), JsonOpts),
                v => JsonSerializer.Deserialize<List<LiveFaqItem>>(v, JsonOpts) ?? new List<LiveFaqItem>())
            .Metadata.SetValueComparer(new ValueComparer<List<LiveFaqItem>>(
                (a, b) => JsonSerializer.Serialize(a ?? new List<LiveFaqItem>(), JsonOpts)
                    == JsonSerializer.Serialize(b ?? new List<LiveFaqItem>(), JsonOpts),
                v => JsonSerializer.Serialize(v ?? new List<LiveFaqItem>(), JsonOpts).GetHashCode(),
                v => JsonSerializer.Deserialize<List<LiveFaqItem>>(
                    JsonSerializer.Serialize(v ?? new List<LiveFaqItem>(), JsonOpts), JsonOpts)
                    ?? new List<LiveFaqItem>()));
        builder.Property(e => e.Testimonials)
            .HasColumnType("jsonb")
            .HasConversion(
                v => JsonSerializer.Serialize(v ?? new List<LiveTestimonialItem>(), JsonOpts),
                v => JsonSerializer.Deserialize<List<LiveTestimonialItem>>(v, JsonOpts) ?? new List<LiveTestimonialItem>())
            .Metadata.SetValueComparer(new ValueComparer<List<LiveTestimonialItem>>(
                (a, b) => JsonSerializer.Serialize(a ?? new List<LiveTestimonialItem>(), JsonOpts)
                    == JsonSerializer.Serialize(b ?? new List<LiveTestimonialItem>(), JsonOpts),
                v => JsonSerializer.Serialize(v ?? new List<LiveTestimonialItem>(), JsonOpts).GetHashCode(),
                v => JsonSerializer.Deserialize<List<LiveTestimonialItem>>(
                    JsonSerializer.Serialize(v ?? new List<LiveTestimonialItem>(), JsonOpts), JsonOpts)
                    ?? new List<LiveTestimonialItem>()));
        builder.Property(e => e.Status).IsRequired().HasConversion<string>().HasMaxLength(20);
        builder.Property(e => e.Version).IsRequired();
        builder.Property(e => e.CreatedAt).IsRequired();
        builder.Property(e => e.UpdatedAt).IsRequired();
        builder.Property(e => e.DeletedAt);

        builder.HasIndex(e => e.Code)
            .IsUnique()
            .HasFilter("\"DeletedAt\" IS NULL")
            .HasDatabaseName("IX_live_sessions_Code");
    }
}
