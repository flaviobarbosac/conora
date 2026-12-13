namespace Conora.Domain.Services;

/// <summary>Resolves the user's IANA/Windows timezone id with Brasília as fallback.</summary>
public static class UserTimeZone
{
    public const string DefaultId = "America/Sao_Paulo";

    private static readonly string WindowsBrazil =
        OperatingSystem.IsWindows() ? "E. South America Standard Time" : DefaultId;

    public static TimeZoneInfo Resolve(string? timeZoneId)
    {
        var id = (timeZoneId ?? string.Empty).Trim();
        if (id.Length == 0)
            return Find(WindowsBrazil) ?? TimeZoneInfo.Utc;

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (TimeZoneNotFoundException)
        {
            return Find(WindowsBrazil) ?? TimeZoneInfo.Utc;
        }
        catch (InvalidTimeZoneException)
        {
            return Find(WindowsBrazil) ?? TimeZoneInfo.Utc;
        }
    }

    public static DateTime ToLocal(DateTime utcNow, string? timeZoneId)
    {
        var utc = utcNow.Kind switch
        {
            DateTimeKind.Unspecified => DateTime.SpecifyKind(utcNow, DateTimeKind.Utc),
            DateTimeKind.Local => utcNow.ToUniversalTime(),
            _ => utcNow
        };
        return TimeZoneInfo.ConvertTimeFromUtc(utc, Resolve(timeZoneId));
    }

    public static string LocalDateKey(DateTime utcNow, string? timeZoneId)
        => DateOnly.FromDateTime(ToLocal(utcNow, timeZoneId)).ToString("yyyy-MM-dd");

    private static TimeZoneInfo? Find(string id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(DefaultId);
            }
            catch
            {
                return null;
            }
        }
    }
}
