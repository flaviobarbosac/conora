using System.Globalization;

namespace Conora.Services;

/// <summary>One daily push listing budget categories whose due day is today.</summary>
public static class BillsDueTodayCopy
{
    public const string Title = "Contas vencendo hoje";
    public const int SendFromHour = 8;

    private static readonly TimeZoneInfo Brazil = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "E. South America Standard Time" : "America/Sao_Paulo");

    public static string Code(int day) => $"BILLS_DUE_{day:00}";

    public static string Body(IEnumerable<string> names) => string.Join(", ", names);

    public static string Route(string competenceYm)
        => "/raio-x?competenceYm=" + Uri.EscapeDataString(competenceYm);

    /// <summary>True when the expense day falls on this calendar day. Days past the month end land on its last day.</summary>
    public static bool IsDueOn(int year, int month, int expenseDay, int todayDay)
        => PaymentDueDay(year, month, expenseDay) == todayDay;

    public static DateTime BrazilLocal(DateTime utcNow)
    {
        var utc = utcNow.Kind switch
        {
            DateTimeKind.Unspecified => DateTime.SpecifyKind(utcNow, DateTimeKind.Utc),
            DateTimeKind.Local => utcNow.ToUniversalTime(),
            _ => utcNow
        };
        return TimeZoneInfo.ConvertTimeFromUtc(utc, Brazil);
    }

    public static bool InSendWindow(DateTime brazilLocal) => brazilLocal.Hour >= SendFromHour;

    private static int PaymentDueDay(int year, int month, int expenseDay)
        => Conora.Domain.Services.PaymentPunctuality.DueDate(year, month, expenseDay).Day;
}
