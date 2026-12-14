using Conora.Domain.Exceptions;

namespace Conora.Domain.Entities;

public class WhatsAppLink : ModelBase, ITenantOwned
{
    public Guid UsuarioId { get; set; }
    public string PhoneE164 { get; private set; } = default!;
    public DateTime LinkedAt { get; private set; }

    private WhatsAppLink()
    {
    }

    public static string NormalizePhone(string phone)
    {
        var digits = new string((phone ?? string.Empty).Where(char.IsDigit).ToArray());
        if (digits.Length is < 10 or > 15)
            throw new ValidationException("phone", "Informe um telefone válido com DDI e DDD.");

        return "+" + digits;
    }

    /// <summary>
    /// Digits for the Cloud API: 55 + DDD + number (12 digits for a landline, 13 for a mobile).
    /// Leading zeros are removed. A number that cannot reach that shape is rejected.
    /// </summary>
    public static string? ToCloudDigits(string? phone)
    {
        var digits = new string((phone ?? "").Where(char.IsDigit).ToArray()).TrimStart('0');
        if (digits.Length is 10 or 11)
            digits = "55" + digits;
        if (digits.Length is not (12 or 13) || !digits.StartsWith("55", StringComparison.Ordinal))
            return null;
        return digits;
    }

    public static WhatsAppLink Create(string phone) => new()
    {
        PhoneE164 = NormalizePhone(phone),
        LinkedAt = DateTime.UtcNow
    };
}
