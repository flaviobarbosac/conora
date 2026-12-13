namespace Conora.Services.Contracts;

public sealed record ConsoleSendResult(int Targeted, int Sent, int Skipped, int Failed, string? Detail);

public sealed record ConsoleEmailSendRequest(
    string Key,
    IReadOnlyList<Guid> UserIds,
    string? Subject = null,
    string? Message = null);

public sealed record ConsoleWhatsAppManualRequest(
    string Template,
    IReadOnlyList<Guid> UserIds,
    string? EventName = null,
    string? Date = null,
    string? Time = null,
    string? UrlSuffix = null,
    string? Message = null);

public sealed record ConsolePushSendRequest(IReadOnlyList<Guid> UserIds, string Body, string? Title = null);

public sealed record ConsoleCustomEmailPreviewRequest(string Subject, string Message, string? Name = null);

public sealed record WhatsAppWindowResponse(bool Open);
