namespace Conora.Domain.Entities;

/// <summary>
/// Temporary row: the person wrote to Conora on WhatsApp. Lives 24 hours so the console
/// can offer a free-text reply inside Meta's session window. Not used for anything else.
/// </summary>
public class WhatsAppInboundWindow
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public Guid UsuarioId { get; private set; }
    public string PhoneE164 { get; private set; } = default!;
    public DateTime ReceivedAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }

    private WhatsAppInboundWindow()
    {
    }

    public static WhatsAppInboundWindow Open(Guid usuarioId, string phoneE164, DateTime receivedAtUtc)
    {
        var at = DateTime.SpecifyKind(receivedAtUtc, DateTimeKind.Utc);
        return new WhatsAppInboundWindow
        {
            UsuarioId = usuarioId,
            PhoneE164 = phoneE164,
            ReceivedAtUtc = at,
            ExpiresAtUtc = at.AddHours(24),
        };
    }

    public void Touch(string phoneE164, DateTime receivedAtUtc)
    {
        var at = DateTime.SpecifyKind(receivedAtUtc, DateTimeKind.Utc);
        if (at < ReceivedAtUtc)
            return;

        if (!string.IsNullOrWhiteSpace(phoneE164))
            PhoneE164 = phoneE164;
        ReceivedAtUtc = at;
        ExpiresAtUtc = at.AddHours(24);
    }

    public bool IsOpen(DateTime utcNow)
        => ExpiresAtUtc > DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
}
