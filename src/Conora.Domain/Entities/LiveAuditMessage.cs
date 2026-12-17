using Conora.Domain.Enums;
using Conora.Domain.Exceptions;

namespace Conora.Domain.Entities;

/// <summary>Per-person live dispatch audit for WhatsApp, push and email. Parallel to the batch job queue.</summary>
public class LiveAuditMessage : ModelBase
{
    public Guid LiveSessionId { get; private set; }
    public LiveAuditChannel Channel { get; private set; }
    public string RecipientName { get; private set; } = "";
    public string RecipientEmail { get; private set; } = "";
    public string RecipientPhone { get; private set; } = "";
    public Guid? UserId { get; private set; }
    public string? TemplateMetaId { get; private set; }
    public string? TemplateName { get; private set; }
    public string? LinkSent { get; private set; }
    public string? MessageContent { get; private set; }
    public string? ProviderMessageId { get; private set; }
    public DateTime ScheduledAtUtc { get; private set; }
    public LiveAuditStatus Status { get; private set; }
    public string? FailureReason { get; private set; }
    public bool WasEmailMailboxFallback { get; private set; }

    private LiveAuditMessage()
    {
    }

    public static LiveAuditMessage Schedule(
        Guid liveSessionId,
        LiveAuditChannel channel,
        string recipientName,
        string recipientEmail,
        string recipientPhone,
        Guid? userId,
        string? templateMetaId,
        string? templateName,
        string? linkSent,
        string? messageContent,
        DateTime scheduledAtUtc) => new()
    {
        LiveSessionId = liveSessionId,
        Channel = channel,
        RecipientName = (recipientName ?? "").Trim(),
        RecipientEmail = (recipientEmail ?? "").Trim().ToLowerInvariant(),
        RecipientPhone = (recipientPhone ?? "").Trim(),
        UserId = userId,
        TemplateMetaId = templateMetaId,
        TemplateName = templateName,
        LinkSent = linkSent,
        MessageContent = messageContent,
        ScheduledAtUtc = DateTime.SpecifyKind(scheduledAtUtc, DateTimeKind.Utc),
        Status = LiveAuditStatus.Pending,
    };

    public void MarkSent(string? providerMessageId = null)
    {
        Status = LiveAuditStatus.Sent;
        ProviderMessageId = providerMessageId;
        FailureReason = null;
    }

    public void MarkFailed(string reason)
    {
        Status = LiveAuditStatus.Failed;
        FailureReason = (reason ?? "").Trim();
        if (FailureReason.Length > 500)
            FailureReason = FailureReason[..500];
    }

    public void MarkMailboxFallbackWhatsApp()
    {
        WasEmailMailboxFallback = true;
    }

    public void EnsureFailedForResend()
    {
        if (Status != LiveAuditStatus.Failed)
            throw new ValidationException("status", "Só reenvia o que falhou.");
    }

    public void ResetPendingForResend()
    {
        EnsureFailedForResend();
        Status = LiveAuditStatus.Pending;
        FailureReason = null;
        ScheduledAtUtc = DateTime.UtcNow;
    }
}
