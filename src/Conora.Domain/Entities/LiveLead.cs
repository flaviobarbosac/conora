using Conora.Domain.Enums;
using Conora.Domain.Exceptions;

namespace Conora.Domain.Entities;

/// <summary>Click or confirmation for a live. Soft-removed when expelled from the console.</summary>
public class LiveLead : ModelBase
{
    public Guid LiveSessionId { get; private set; }
    public LiveLeadKind Kind { get; private set; }
    public string Name { get; private set; } = "";
    public string Email { get; private set; } = "";
    public string Phone { get; private set; } = "";
    public bool IsConoraUser { get; private set; }
    public Guid? UserId { get; private set; }
    public string? Source { get; private set; }

    private LiveLead()
    {
    }

    public static LiveLead RecordClick(
        Guid liveSessionId,
        string? name,
        string? email,
        string? phone,
        bool isConoraUser,
        Guid? userId,
        string? source)
    {
        var cleanName = (name ?? "").Trim();
        if (cleanName.Length == 0)
            throw new ValidationException("name", "Clique só é registrado com nome.");

        return new()
        {
            LiveSessionId = liveSessionId,
            Kind = LiveLeadKind.Click,
            Name = cleanName,
            Email = NormalizeEmail(email),
            Phone = (phone ?? "").Trim(),
            IsConoraUser = isConoraUser,
            UserId = userId,
            Source = NormalizeSource(source),
        };
    }

    public static LiveLead Confirm(
        Guid liveSessionId,
        string name,
        string email,
        string phone,
        bool isConoraUser,
        Guid? userId,
        string? source)
    {
        var cleanName = (name ?? "").Trim();
        if (cleanName.Length == 0)
            throw new ValidationException("name", "Informe o nome.");
        var cleanEmail = NormalizeEmail(email);
        if (cleanEmail.Length == 0)
            throw new ValidationException("email", "Informe o e-mail.");
        var cleanPhone = (phone ?? "").Trim();
        if (cleanPhone.Length == 0)
            throw new ValidationException("phone", "Informe o telefone.");

        return new()
        {
            LiveSessionId = liveSessionId,
            Kind = LiveLeadKind.Confirmed,
            Name = cleanName,
            Email = cleanEmail,
            Phone = cleanPhone,
            IsConoraUser = isConoraUser,
            UserId = userId,
            Source = NormalizeSource(source),
        };
    }

    public void SoftRemove() => DeletedAt = DateTime.UtcNow;

    public static string MaskedName(string name)
    {
        var parts = (name ?? "").Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return "";
        if (parts.Length == 1)
            return parts[0];
        var last = parts[^1];
        var initial = last.Length == 0 ? "" : char.ToUpperInvariant(last[0]) + ".";
        return parts[0] + " " + initial;
    }

    private static string NormalizeEmail(string? email) => (email ?? "").Trim().ToLowerInvariant();

    private static string? NormalizeSource(string? source)
    {
        var clean = (source ?? "").Trim().ToLowerInvariant();
        return clean is "push" or "email" or "whatsapp" or "direct" ? clean : null;
    }
}
