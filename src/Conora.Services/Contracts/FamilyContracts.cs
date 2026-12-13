using Conora.Domain.Entities;
using Conora.Domain.Enums;

namespace Conora.Services.Contracts;

public sealed record FamilyMemberUserResponse(
    Guid UsuarioId,
    string Name,
    string Email,
    bool IsSelf,
    bool IsBudgetOwner);

public sealed record FamilyInviteRequest(string Email);

public sealed record FamilyInviteResponse(
    Guid Id,
    string Email,
    DateTime ExpiresAt,
    DateTime? AcceptedAt,
    DateTime? CancelledAt,
    bool IsOpen);

public sealed record FamilyQrInviteResponse(
    Guid Id,
    string Token,
    DateTime ExpiresAt,
    string JoinUrl);

public sealed record FamilyInvitePreviewResponse(
    string Status,
    string InviterName,
    string Email,
    DateTime? ExpiresAt);

public sealed record FamilyNoticeResponse(Guid Id, string Kind, string Message, DateTime CreatedAt, bool IsRead);

public sealed record FamilyOwnerTransferResponse(
    Guid Id,
    Guid FromUsuarioId,
    string FromName,
    Guid ToUsuarioId,
    string ToName,
    DateTime ExpiresAt,
    bool IsOpen,
    bool IsIncoming,
    bool IsAuthorized = false,
    string? AuthorizeUrl = null);

public sealed record FamilyOwnerTransferRequest(Guid ToUsuarioId);

public sealed record FamilyGroupResponse(
    Guid? GroupId,
    Guid? BudgetOwnerUsuarioId,
    bool IsBudgetOwner,
    bool CanLeave,
    IReadOnlyList<FamilyMemberUserResponse> Members,
    IReadOnlyList<FamilyInviteResponse> PendingInvites,
    IReadOnlyList<FamilyNoticeResponse> Notices,
    FamilyOwnerTransferResponse? PendingOwnerTransfer);

public sealed record UpdateProfileRequest(
    string Name,
    string? Phone = null,
    string? Cep = null,
    string? Logradouro = null,
    string? Numero = null,
    string? Bairro = null,
    string? Municipio = null,
    string? Uf = null);

public sealed record UpdatePreferencesRequest(
    string ThemeId,
    bool QuietMode,
    bool EmailsEnabled,
    int ReserveTargetMonths,
    int MonthCloseDay,
    bool IncludeAbsoluteValuesInRetrospective,
    bool VoiceEntryConfirm = true,
    int BudgetAlertPercent = 70,
    bool PhotoEvolutionEnabled = true,
    bool HomeJourneyTimelineEnabled = true,
    bool WhatsAppNoticesEnabled = false,
    bool VoiceEnabled = false,
    bool SpendingTickerEnabled = false,
    int DailyReminderHour = 18,
    bool PushDailyReminderEnabled = true,
    bool PushSummariesEnabled = true,
    bool PushTipsEnabled = true,
    bool PushNewsEnabled = true);

public sealed record JornadaDiagnosticoResponse(
    bool? RendaFixa,
    bool? Divida,
    bool? Patrimonio,
    bool? ProjetoVida);

public sealed record UpdateJornadaRequest(string? Display, JornadaDiagnosticoResponse? Answers);

public sealed record ProfileResponse(
    Guid UsuarioId,
    string Name,
    string Email,
    bool OnboardingCompleted,
    string ThemeId,
    bool QuietMode,
    bool EmailsEnabled,
    int ReserveTargetMonths,
    int MonthCloseDay,
    bool IncludeAbsoluteValuesInRetrospective,
    bool VoiceEntryConfirm = true,
    bool HasAppleLogin = false,
    int BudgetAlertPercent = 70,
    bool PhotoEvolutionEnabled = true,
    bool HomeJourneyTimelineEnabled = true,
    string? Phone = null,
    string? Cep = null,
    DateTime? ContractAcknowledgedAt = null,
    bool HasPhoto = false,
    string? PhotoContentHash = null,
    string HomeJourneyDisplay = User.HomeJourneyShown,
    JornadaDiagnosticoResponse? JornadaDiagnostico = null,
    string? Logradouro = null,
    string? Numero = null,
    string? Bairro = null,
    string? Municipio = null,
    string? Uf = null,
    bool WhatsAppNoticesEnabled = false,
    bool WelcomeVideoSeen = false,
    bool VoiceEnabled = false,
    string? AcquisitionChannel = null,
    bool SpendingTickerEnabled = false,
    int DailyReminderHour = 18,
    bool PushDailyReminderEnabled = true,
    bool PushSummariesEnabled = true,
    bool PushTipsEnabled = true,
    bool PushNewsEnabled = true,
    bool PushPermissionExplained = false,
    string? PriorTrackingAnswer = null,
    DateTime? RestartFromUtc = null);

public sealed record CaptureAcquisitionRequest(string? Referrer);

public sealed record ProfilePhotoContent(byte[] Content, string ContentType, string ContentHash);

public sealed record CategoryMemberBreakdownRow(
    Guid UsuarioId,
    string Name,
    decimal Amount);

public sealed record CategoryMemberBreakdownResponse(
    string CompetenceYm,
    string CategoryKey,
    string CategoryName,
    SharingScope Scope,
    decimal Total,
    IReadOnlyList<CategoryMemberBreakdownRow> Members);
