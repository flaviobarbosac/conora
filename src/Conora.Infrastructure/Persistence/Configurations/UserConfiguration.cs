using Conora.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Conora.Infrastructure.Persistence.Configurations;

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users");
        builder.HasKey(u => u.Id);

        builder.Property(u => u.Name).IsRequired().HasMaxLength(200);
        builder.Property(u => u.Email).IsRequired().HasMaxLength(320);
        builder.Property(u => u.Phone).HasMaxLength(32);
        builder.Property(u => u.Cep).HasMaxLength(9);
        builder.Property(u => u.Logradouro).HasMaxLength(160);
        builder.Property(u => u.Numero).HasMaxLength(20);
        builder.Property(u => u.Bairro).HasMaxLength(120);
        builder.Property(u => u.Municipio).HasMaxLength(120);
        builder.Property(u => u.Uf).HasMaxLength(2);
        builder.Property(u => u.Latitude);
        builder.Property(u => u.Longitude);
        builder.Property(u => u.Cpf).HasMaxLength(11);
        builder.Property(u => u.PasswordHash).HasMaxLength(500);
        builder.Property(u => u.PasswordResetTokenHash).HasMaxLength(64);
        builder.Property(u => u.EmailVerificationTokenHash).HasMaxLength(64);
        builder.Property(u => u.GoogleId).HasMaxLength(100);
        builder.Property(u => u.AppleId).HasMaxLength(100);
        builder.Property(u => u.EmailVerified).IsRequired();
        builder.Property(u => u.OnboardingCompleted).IsRequired();
        builder.Property(u => u.WelcomeVideoSeen).IsRequired().HasDefaultValue(false);
        builder.Property(u => u.IsTrainingStudent).IsRequired().HasDefaultValue(false);
        builder.Property(u => u.TrialEndsAtUtc);
        builder.Property(u => u.TrialEndingNoticeForUtc);
        builder.Property(u => u.AcquisitionChannel).HasMaxLength(32);
        builder.Property(u => u.AcquisitionDetail).HasMaxLength(500);
        builder.Property(u => u.AcquisitionCapturedAtUtc);
        builder.Property(u => u.BudgetNudgeDay1SentAtUtc);
        builder.Property(u => u.BudgetNudgeDay3SentAtUtc);
        builder.Property(u => u.ComplimentaryAccessIndefinite).IsRequired().HasDefaultValue(false);
        builder.Property(u => u.ComplimentaryAccessUntilUtc);
        builder.Property(u => u.ThemeId).IsRequired().HasMaxLength(40);
        builder.Property(u => u.QuietMode).IsRequired();
        builder.Property(u => u.EmailsEnabled).IsRequired().HasDefaultValue(true);
        builder.Property(u => u.UsageEmailStep).IsRequired().HasDefaultValue(0);
        builder.Property(u => u.UsageEmailSentAt);
        builder.Property(u => u.UsageEmailCatchUp).IsRequired().HasDefaultValue(false);
        builder.Property(u => u.WhatsAppNoticesEnabled).IsRequired().HasDefaultValue(true);
        builder.Property(u => u.ReserveTargetMonths).IsRequired();
        builder.Property(u => u.MonthCloseDay).IsRequired();
        builder.Property(u => u.IncludeAbsoluteValuesInRetrospective).IsRequired();
        builder.Property(u => u.VoiceEntryConfirm).IsRequired().HasDefaultValue(true);
        builder.Property(u => u.VoiceEnabled).IsRequired().HasDefaultValue(false);
        builder.Property(u => u.SpendingTickerEnabled).IsRequired().HasDefaultValue(false);
        builder.Property(u => u.BudgetAlertPercent).IsRequired().HasDefaultValue(70);
        builder.Property(u => u.PhotoEvolutionEnabled).IsRequired().HasDefaultValue(true);
        builder.Property(u => u.HomeJourneyTimelineEnabled).IsRequired().HasDefaultValue(true);
        builder.Property(u => u.HomeJourneyDisplay).IsRequired().HasMaxLength(16).HasDefaultValue(User.HomeJourneyShown);
        builder.Property(u => u.JornadaRendaFixa);
        builder.Property(u => u.JornadaDivida);
        builder.Property(u => u.JornadaPatrimonio);
        builder.Property(u => u.JornadaProjetoVida);
        builder.Property(u => u.PhotoObjectKey).HasMaxLength(500);
        builder.Property(u => u.PhotoContentHash).HasMaxLength(64);
        builder.Property(u => u.PhotoContentType).HasMaxLength(100);
        builder.Property(u => u.ContractAcknowledgedAt);
        builder.Property(u => u.TimeZoneId).HasMaxLength(64);
        builder.Property(u => u.LastOpenedAtUtc);
        builder.Property(u => u.DailyReminderHour).IsRequired().HasDefaultValue(18);
        builder.Property(u => u.PushDailyReminderEnabled).IsRequired().HasDefaultValue(true);
        builder.Property(u => u.PushSummariesEnabled).IsRequired().HasDefaultValue(true);
        builder.Property(u => u.PushTipsEnabled).IsRequired().HasDefaultValue(true);
        builder.Property(u => u.PushNewsEnabled).IsRequired().HasDefaultValue(true);
        builder.Property(u => u.RestartFromUtc);
        builder.Property(u => u.PriorTrackingAnswer).HasMaxLength(32);
        builder.Property(u => u.PushPermissionExplained).IsRequired().HasDefaultValue(false);
        builder.Property(u => u.DailyReminderSnoozeUntilUtc);
        builder.Property(u => u.Version).IsRequired();
        builder.Property(u => u.CreatedAt).IsRequired();
        builder.Property(u => u.UpdatedAt).IsRequired();
        builder.Property(u => u.DeletedAt);

        builder.HasIndex(u => u.Email)
            .IsUnique()
            .HasFilter("\"DeletedAt\" IS NULL")
            .HasDatabaseName("IX_Users_Email");

        builder.HasIndex(u => u.GoogleId)
            .IsUnique()
            .HasFilter("\"GoogleId\" IS NOT NULL AND \"DeletedAt\" IS NULL")
            .HasDatabaseName("IX_Users_GoogleId");

        builder.HasIndex(u => u.AppleId)
            .IsUnique()
            .HasFilter("\"AppleId\" IS NOT NULL AND \"DeletedAt\" IS NULL")
            .HasDatabaseName("IX_Users_AppleId");

        builder.HasIndex(u => u.Cpf)
            .IsUnique()
            .HasFilter("\"Cpf\" IS NOT NULL AND \"DeletedAt\" IS NULL")
            .HasDatabaseName("IX_Users_Cpf");

        builder.HasIndex(u => u.PasswordResetTokenHash)
            .IsUnique()
            .HasFilter("\"PasswordResetTokenHash\" IS NOT NULL")
            .HasDatabaseName("IX_Users_PasswordResetTokenHash");

        builder.HasIndex(u => u.EmailVerificationTokenHash)
            .IsUnique()
            .HasFilter("\"EmailVerificationTokenHash\" IS NOT NULL")
            .HasDatabaseName("IX_Users_EmailVerificationTokenHash");
    }
}
