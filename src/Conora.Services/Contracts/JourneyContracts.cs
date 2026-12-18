namespace Conora.Services.Contracts;

public sealed record JourneyTrackRequest(string Path, string Kind);

/// <summary>One step on the abandonment timeline. Path is set for journey screens.</summary>
public sealed record JourneyTimelineStep(DateTime At, string Kind, string? Path);

public sealed record JourneyAbandonmentRow(
    Guid UsuarioId,
    string Email,
    string Name,
    DateTime? FirstLoginAt,
    DateTime? LastSeenAt,
    string? FirstPath,
    string? LastPath,
    bool HasEntry,
    bool OnboardingCompleted,
    IReadOnlyList<string> PathTrail,
    IReadOnlyList<JourneyTimelineStep> Timeline);
