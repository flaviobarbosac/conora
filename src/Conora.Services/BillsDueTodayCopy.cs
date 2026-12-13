using System.Globalization;

namespace Conora.Services;

/// <summary>Push listing budget categories due in two days.</summary>
public static class BillsDueTodayCopy
{
    public const string Title = "Conta chegando";
    public const int SendFromHour = 8;
    public const int DaysAhead = 2;

    private static readonly TimeZoneInfo Brazil = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "E. South America Standard Time" : "America/Sao_Paulo");

    public static string Code(int year, int month, int dueDay) => $"BILLS_SOON_{year:0000}{month:00}_{dueDay:00}";

    public static string Body(IEnumerable<string> names)
    {
        var list = names.ToList();
        if (list.Count == 1)
            return $"A conta de {list[0]} vence depois de amanhã. Já está separada?";
        return $"Contas vencendo depois de amanhã: {string.Join(", ", list)}. Já estão separadas?";
    }

    public static string Route(string competenceYm)
        => "/orcamento?competenceYm=" + Uri.EscapeDataString(competenceYm);

    /// <summary>True when the expense day falls on the calendar day two days from today.</summary>
    public static bool IsDueInTwoDays(int year, int month, int expenseDay, DateTime localToday)
    {
        var target = localToday.Date.AddDays(DaysAhead);
        var due = Conora.Domain.Services.PaymentPunctuality.DueDate(year, month, expenseDay);
        return due.Year == target.Year && due.Month == target.Month && due.Day == target.Day;
    }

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
}
