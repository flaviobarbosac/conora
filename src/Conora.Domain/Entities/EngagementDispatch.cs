using Conora.Domain.Enums;

namespace Conora.Domain.Entities;

/// <summary>One engagement push (or journey e-mail) that left for a user.</summary>
public class EngagementDispatch : ModelBase, ITenantOwned
{
    public Guid UsuarioId { get; set; }
    public EngagementKind Kind { get; private set; }
    public string VariantKey { get; private set; } = default!;
    public string? JourneyStep { get; private set; }
    public DateTime SentAtUtc { get; private set; }
    public string Channel { get; private set; } = "push";
    public string? Action { get; private set; }
    public DateTime? ActionAtUtc { get; private set; }

    private EngagementDispatch()
    {
    }

    public static EngagementDispatch Record(
        EngagementKind kind,
        string variantKey,
        DateTime sentAtUtc,
        string channel = "push",
        string? journeyStep = null)
        => new()
        {
            Kind = kind,
            VariantKey = (variantKey ?? string.Empty).Trim(),
            JourneyStep = string.IsNullOrWhiteSpace(journeyStep) ? null : journeyStep.Trim(),
            SentAtUtc = sentAtUtc,
            Channel = string.IsNullOrWhiteSpace(channel) ? "push" : channel.Trim().ToLowerInvariant()
        };

    public void MarkAction(string action, DateTime atUtc)
    {
        Action = (action ?? string.Empty).Trim();
        ActionAtUtc = atUtc;
    }
}
