using Conora.Domain.Entities;
using Conora.Services;
using Xunit;

namespace Conora.UnitTests;

public class UsageEmailTests
{
    [Fact]
    public void Catalog_lists_every_outbound_message_and_the_six_lessons()
    {
        var emails = ConoraEmailCatalog.Previews("https://conora.com.br");

        Assert.Equal(20, emails.Count);
        Assert.Contains(emails, email => email.Key == "feedback-resposta");
        Assert.Equal(6, emails.Count(email => email.Key.StartsWith("uso-")));
        Assert.Contains(emails, email => email.Subject == "Bem-vindo ao Conora");
        Assert.Contains(emails, email => email.Subject == "Exclusão de dados");
    }

    [Fact]
    public void First_lesson_is_photo_or_manual_only()
    {
        var lesson = ConoraEmailCatalog.Lesson(1, "https://conora.com.br");
        var text = string.Join(" ", lesson.Content.Paragraphs.Concat(lesson.Content.Steps.Select(step => step.Title + " " + step.Description)));

        Assert.Equal("Como lançar no Conora", lesson.Subject);
        Assert.Contains("foto", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("lápis", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("voz", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("WhatsApp", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void New_person_waits_until_the_next_day_and_then_one_per_day()
    {
        var created = new DateTime(2026, 11, 30, 15, 0, 0, DateTimeKind.Utc);
        var sameDay = new DateTime(2026, 11, 30, 22, 0, 0, DateTimeKind.Utc);
        var nextDay = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        var laterSameNextDay = new DateTime(2026, 12, 1, 20, 0, 0, DateTimeKind.Utc);
        var dayAfter = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);

        Assert.False(UsageEmailPace.IsDue(created, null, sameDay));
        Assert.True(UsageEmailPace.IsDue(created, null, nextDay));
        Assert.False(UsageEmailPace.IsDue(created, nextDay, laterSameNextDay));
        Assert.True(UsageEmailPace.IsDue(created, nextDay, dayAfter));
    }

    [Fact]
    public void Catch_up_stops_after_the_sixth_lesson()
    {
        var user = User.Create("Ana", "ana@example.com");

        for (var step = 0; step < 6; step++)
            user.MarkUsageEmailSent(DateTime.UtcNow);

        Assert.Equal(6, user.UsageEmailStep);
        Assert.False(user.UsageEmailCatchUp);
    }
}
