namespace Conora.Domain.Services;

/// <summary>
/// Day-1 and day-3 tasting nudges use Brazil calendar days since account creation.
/// Day 0 = signup day; day 1 = next calendar day; day 3 = three days later.
/// </summary>
public static class TrialBudgetNudgePace
{
    public static int CalendarDaysSinceSignup(DateTime createdAtUtc, DateTime nowUtc)
    {
        var created = UsageEmailLocalDate(createdAtUtc);
        var today = UsageEmailLocalDate(nowUtc);
        return (int)(today - created).TotalDays;
    }

    public static bool IsDay1Due(DateTime createdAtUtc, DateTime? sentAtUtc, DateTime nowUtc)
    {
        if (sentAtUtc is not null)
            return false;
        return CalendarDaysSinceSignup(createdAtUtc, nowUtc) >= 1;
    }

    public static bool IsDay3Due(DateTime createdAtUtc, DateTime? sentAtUtc, DateTime nowUtc)
    {
        if (sentAtUtc is not null)
            return false;
        return CalendarDaysSinceSignup(createdAtUtc, nowUtc) >= 3;
    }

    private static DateTime UsageEmailLocalDate(DateTime utc)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(
            OperatingSystem.IsWindows() ? "E. South America Standard Time" : "America/Sao_Paulo");
        var specified = utc.Kind == DateTimeKind.Utc ? utc : DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(specified, zone).Date;
    }
}
