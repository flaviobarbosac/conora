namespace Conora.Repository.Interface;

public interface IConsoleRepository
{
    Task<ConsoleReadModel> ReadAsync(CancellationToken ct);

    /// <summary>Last 30 days of journey screens and business audit actions, capped at 200 people.</summary>
    Task<IReadOnlyList<JourneyAbandonmentReadModel>> ListJourneyAbandonmentAsync(CancellationToken ct);
}

public sealed record JourneyTimelineReadModel(DateTime At, string Kind, string? Path);

public sealed record JourneyAbandonmentReadModel(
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
    IReadOnlyList<JourneyTimelineReadModel> Timeline);
