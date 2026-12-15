namespace Conora.Services.Contracts;

public sealed record LiveFaqItemDto(string Question, string Answer);

public sealed record LiveTestimonialItemDto(string Name, string Text, string? PhotoUrl);

public sealed record LiveSessionUpsertRequest(
    string? Code,
    string Theme,
    string? Headline,
    string? Subheadline,
    string? Urgency,
    string? Guarantee,
    string EventDate,
    string EventTime,
    string? Script,
    string? PromoPath,
    string? ExternalUrl,
    string? YoutubeUrl,
    IReadOnlyList<LiveFaqItemDto>? Faq,
    IReadOnlyList<LiveTestimonialItemDto>? Testimonials);

public sealed record LiveSessionIndex(
    int Clicks,
    int Confirmed,
    int ConoraUsers,
    int NonUsers,
    double ClickToConfirmPercent,
    int WhatsAppPending,
    int WhatsAppSent,
    int WhatsAppFailed);

public sealed record LiveSessionSummary(
    Guid Id,
    string Code,
    string Theme,
    string EventDate,
    string EventTime,
    string Status,
    string PromoUrl,
    LiveSessionIndex Index);

public sealed record LiveLeadRow(
    Guid Id,
    string Kind,
    string Name,
    string MaskedName,
    string Email,
    string Phone,
    bool IsConoraUser,
    string? Source,
    DateTime CreatedAt);

public sealed record LiveSessionDetail(
    Guid Id,
    string Code,
    string Theme,
    string Headline,
    string Subheadline,
    string Urgency,
    string Guarantee,
    string EventDate,
    string EventTime,
    string Script,
    string PromoPath,
    string PromoUrl,
    string ExternalUrl,
    string YoutubeUrl,
    IReadOnlyList<LiveFaqItemDto> Faq,
    IReadOnlyList<LiveTestimonialItemDto> Testimonials,
    string Status,
    LiveSessionIndex Index,
    IReadOnlyList<LiveLeadRow> Clicks,
    IReadOnlyList<LiveLeadRow> Confirmed);

public sealed record LivePublicPage(
    string Code,
    string Theme,
    string Headline,
    string Subheadline,
    string Urgency,
    string Guarantee,
    string EventDate,
    string EventTime,
    string Script,
    string YoutubeUrl,
    IReadOnlyList<LiveFaqItemDto> Faq,
    IReadOnlyList<LiveTestimonialItemDto> Testimonials,
    string? ExternalUrlAfterConfirm,
    int ConfirmedCount,
    bool ShowSocialProof,
    IReadOnlyList<string> SocialProofNames,
    bool IsConoraUser,
    string? KnownName,
    string? KnownEmail,
    string? KnownPhone);

public sealed record LiveClickRequest(string? Source);

public sealed record LiveConfirmRequest(
    string? Name,
    string? Email,
    string? Phone,
    string? Source);

public sealed record LiveConfirmResponse(
    bool Confirmed,
    string? ExternalUrl,
    string MaskedName);
