namespace Conora.Services;

/// <summary>One usage lesson per calendar day in Brazil, starting the day after the person enters.</summary>
public static class UsageEmailPace
{
    public static bool IsDue(DateTime createdAtUtc, DateTime? lastSentUtc, DateTime nowUtc)
    {
        var today = LocalDate(nowUtc);
        if (LocalDate(createdAtUtc) >= today)
            return false;
        if (lastSentUtc is null)
            return true;
        return LocalDate(lastSentUtc.Value) < today;
    }

    public static DateTime LocalDate(DateTime utc)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(
            OperatingSystem.IsWindows() ? "E. South America Standard Time" : "America/Sao_Paulo");
        var specified = utc.Kind == DateTimeKind.Utc ? utc : DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(specified, zone).Date;
    }
}
