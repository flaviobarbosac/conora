using Conora.Domain.Services;
using Xunit;

namespace Conora.UnitTests;

public class TrialBudgetNudgePaceTests
{
    [Fact]
    public void Day1_due_on_next_calendar_day_once()
    {
        var created = new DateTime(2026, 12, 1, 15, 0, 0, DateTimeKind.Utc);
        var day0 = new DateTime(2026, 12, 1, 20, 0, 0, DateTimeKind.Utc);
        var day1 = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);

        Assert.False(TrialBudgetNudgePace.IsDay1Due(created, null, day0));
        Assert.True(TrialBudgetNudgePace.IsDay1Due(created, null, day1));
        Assert.False(TrialBudgetNudgePace.IsDay1Due(created, day1, day1));
    }

    [Fact]
    public void Day3_due_from_third_calendar_day()
    {
        var created = new DateTime(2026, 12, 1, 15, 0, 0, DateTimeKind.Utc);
        var day2 = new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);
        var day3 = new DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);

        Assert.False(TrialBudgetNudgePace.IsDay3Due(created, null, day2));
        Assert.True(TrialBudgetNudgePace.IsDay3Due(created, null, day3));
    }
}
