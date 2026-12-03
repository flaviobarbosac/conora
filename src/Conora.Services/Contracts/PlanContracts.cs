using Conora.Domain.Enums;

namespace Conora.Services.Contracts;

/// <summary>
/// Development / Testing only: activates a plan with a local stub token. Production plans come
/// from <see cref="StoreConfirmRequest"/> (validated with the store) and store notifications.
/// </summary>
public sealed record SubscribeRequest(PlanKind Plan, string? StorePurchaseToken = null);

/// <summary>
/// Sent by the app after the native purchase sheet. Channel: 1 = Google Play, 2 = App Store.
/// TransactionId is the Apple transaction id (or Google order id); PurchaseToken is the Google token.
/// </summary>
public sealed record StoreConfirmRequest(int Channel, string ProductId, string TransactionId, string? PurchaseToken);

/// <summary>Store-confirmed subscription state to mirror on the user's workspace subscription.</summary>
public sealed record StorePurchaseConfirmation(
    Guid UsuarioId,
    PlanKind Plan,
    string Store,
    string ProductId,
    string StoreSubscriptionId,
    DateTime? ExpiresAt,
    bool Entitled);

public sealed record PlanOfferResponse(
    PlanKind Kind,
    PlanTier Tier,
    bool Yearly,
    decimal Price,
    decimal MonthlyEquivalent,
    int? MaxExtraMembers);

/// <summary>
/// Plan is null while the workspace has no subscription (trial). Phase drives the UI:
/// Trial/Subscribed = full access, Grace/Expired = read-only, Blocked = plans screen only.
/// </summary>
public sealed record PlanResponse(
    PlanKind? Plan,
    PlanTier? Tier,
    bool Yearly,
    SubscriptionStatus Status,
    DateTime? ExpiresAt,
    bool IsReadOnly,
    decimal? Price,
    AccessPhase Phase,
    DateTime TrialEndsAt,
    DateTime BlockAt,
    int DaysLeft,
    bool CoveredByFamily,
    IReadOnlyList<PlanOfferResponse> Offers,
    bool IsTrainingStudent,
    bool HasFullAccess,
    bool EverSubscribed,
    /// <summary>Commercial label from PlanKind, e.g. "Individual mensal". Null when not subscribed.</summary>
    string? PlanLabel = null,
    /// <summary>Hotmart cancel: until this instant the account can only export. Null otherwise.</summary>
    DateTime? ExportOnlyUntil = null,
    /// <summary>Console grant with no end date. Phase is Granted.</summary>
    bool GrantIndefinite = false);

public sealed record ConsoleUserAccessResponse(
    Guid Id,
    string Name,
    string Email,
    DateTime? TrialEndsAtUtc,
    bool ComplimentaryIndefinite,
    DateTime? ComplimentaryUntilUtc,
    DateTime CreatedAt,
    string Plan,
    bool InTrial,
    DateTime TastingEndsAt,
    IReadOnlyList<string> SharedMonths,
    string? Phone,
    string? Municipio,
    string? Uf,
    string AccessGroup,
    string? AcquisitionChannel = null);

public sealed record LiveBroadcastRequest(
    string Template,
    IReadOnlyList<Guid> UserIds,
    string EventName,
    string? Date,
    string? Time,
    string UrlSuffix);

public sealed record LiveBroadcastResult(int Targeted, int Sent, int Skipped, int Failed, string? Detail);

public sealed record ScheduleLiveBroadcastRequest(
    IReadOnlyList<string> Templates,
    IReadOnlyList<Guid> UserIds,
    IReadOnlyList<string> AccessGroups,
    string EventName,
    string? Date,
    string? Time,
    string UrlSuffix,
    string ScheduledLocal);

public sealed record LiveBroadcastJobResponse(
    Guid Id,
    IReadOnlyList<string> Templates,
    IReadOnlyList<string> AccessGroups,
    string EventName,
    string EventDate,
    string EventTime,
    string LiveUrl,
    string ScheduledLocal,
    DateTime ScheduledAtUtc,
    string Status,
    int Targeted,
    int Sent,
    int Skipped,
    int Failed,
    string? Detail,
    DateTime CreatedAt);

public sealed record SetUserPlanRequest(PlanKind Plan);

public sealed record SetTrialEndRequest(DateOnly EndsOn);

public sealed record SetAccessGrantRequest(bool Indefinite, DateOnly? Until);

public sealed record MonthShareResponse(
    Guid Id,
    Guid ClientUsuarioId,
    Guid ConsultantUsuarioId,
    string ConsultantEmail,
    string CompetenceYm);

public sealed record SharedMonthClientResponse(
    Guid ClientUsuarioId,
    string Name,
    string Email,
    IReadOnlyList<string> Months);

