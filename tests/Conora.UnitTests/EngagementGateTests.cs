using Conora.Domain.Entities;
using Conora.Domain.Enums;
using Conora.Domain.Services;
using Conora.Services.Engagement;
using Xunit;

namespace Conora.UnitTests;

public class EngagementGateTests
{
    [Fact]
    public void Standard_trial_is_30_days()
    {
        Assert.Equal(30, AccessPolicy.StandardTrialDays);
        Assert.Equal(30, AccessPolicy.TrialDaysFor(false));
        Assert.Equal(90, AccessPolicy.TrialDaysFor(true));
    }

    [Fact]
    public void Daily_reminder_copy_fits_lock_screen()
    {
        foreach (var copy in EngagementCopy.DailyReminder.Where(c => c.Context is null))
        {
            Assert.True(copy.Title.Length <= 30, copy.Key + " title");
            var body = EngagementCopy.Format(copy.Body, "Flavio", streak: 9);
            Assert.True(body.Length <= 90, copy.Key + " body " + body.Length);
        }
    }

    [Fact]
    public void Preference_gate_respects_toggles()
    {
        var user = User.Create("A", "a@b.com");
        user.UpdatePreferences(
            "clareza", false, true, 6, 1, false,
            pushDailyReminderEnabled: false,
            pushSummariesEnabled: true,
            pushTipsEnabled: false,
            pushNewsEnabled: true);

        Assert.False(EngagementDispatchService.PreferenceAllows(user, EngagementKind.DailyReminder));
        Assert.True(EngagementDispatchService.PreferenceAllows(user, EngagementKind.WeeklySummary));
        Assert.False(EngagementDispatchService.PreferenceAllows(user, EngagementKind.Journey));
        Assert.True(EngagementDispatchService.PreferenceAllows(user, EngagementKind.Milestone));
        Assert.True(EngagementDispatchService.PreferenceAllows(user, EngagementKind.BillDueSoon));
    }

    [Fact]
    public void Ignored_streak_counts_until_action()
    {
        var now = DateTime.UtcNow;
        var rows = new List<EngagementDispatch>
        {
            EngagementDispatch.Record(EngagementKind.DailyReminder, "a", now.AddHours(-1)),
            EngagementDispatch.Record(EngagementKind.DailyReminder, "b", now.AddHours(-4)),
            EngagementDispatch.Record(EngagementKind.DailyReminder, "c", now.AddHours(-8)),
        };
        Assert.Equal(3, EngagementDispatchService.IgnoredStreak(rows));

        rows[0].MarkAction("launch", now);
        Assert.Equal(0, EngagementDispatchService.IgnoredStreak(rows));
    }

    [Fact]
    public void Journey_routes_match_plan()
    {
        Assert.Equal("/lancamentos/novo", EngagementCopy.JourneyRoute("D0"));
        Assert.Equal("/orcamento", EngagementCopy.JourneyRoute("D1"));
        Assert.Equal("/diagnostico", EngagementCopy.JourneyRoute("D3"));
        Assert.Equal("/jornada/como-controlava", EngagementCopy.JourneyRoute("D10"));
        Assert.Equal("/raio-x", EngagementCopy.JourneyRoute("D30"));
        Assert.Equal("/configuracoes", EngagementCopy.JourneyRoute("D18"));
    }

    [Fact]
    public void Day_zero_normalizes_date()
    {
        var mark = DayZeroMark.Mark("2026-12-13", DateTime.UtcNow);
        Assert.Equal("2026-12-13", mark.LocalDate);
        Assert.Throws<Conora.Domain.Exceptions.ValidationException>(() => DayZeroMark.Mark("13/12/2026", DateTime.UtcNow));
    }
}
