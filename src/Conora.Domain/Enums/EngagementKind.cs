namespace Conora.Domain.Enums;

/// <summary>Push triggers that go through the engagement gate (habit / product nudges).</summary>
public enum EngagementKind
{
    DailyReminder = 1,
    DailySnooze = 2,
    Journey = 3,
    StreakCelebrate = 4,
    StreakAtRisk = 5,
    WeeklySummary = 6,
    MonthCloseInvite = 7,
    MonthClosed = 8,
    BillDueSoon = 9,
    BudgetAttention = 10,
    FamilyActivity = 11,
    TrialConversion = 12,
    Reengagement = 13,
    Milestone = 14
}
