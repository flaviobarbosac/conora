namespace Conora.Domain.Entities;

/// <summary>
/// Marks a calendar day (in the user's timezone date) as "spent nothing".
/// Counts toward the launch streak without creating a money entry.
/// </summary>
public class DayZeroMark : ModelBase, ITenantOwned
{
    public Guid UsuarioId { get; set; }
    /// <summary>Local calendar day as yyyy-MM-dd in the user's timezone.</summary>
    public string LocalDate { get; private set; } = default!;
    public DateTime MarkedAtUtc { get; private set; }

    private DayZeroMark()
    {
    }

    public static DayZeroMark Mark(string localDate, DateTime markedAtUtc)
        => new()
        {
            LocalDate = Normalize(localDate),
            MarkedAtUtc = markedAtUtc
        };

    public static string Normalize(string localDate)
    {
        var value = (localDate ?? string.Empty).Trim();
        if (value.Length != 10 || !DateOnly.TryParseExact(value, "yyyy-MM-dd", out _))
            throw new Exceptions.ValidationException("localDate", "Informe a data no formato aaaa-mm-dd.");
        return value;
    }
}
