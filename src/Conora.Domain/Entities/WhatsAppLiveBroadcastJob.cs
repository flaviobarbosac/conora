using Conora.Domain.Enums;
using Conora.Domain.Exceptions;

namespace Conora.Domain.Entities;

/// <summary>Operator-queued WhatsApp live broadcast. Global (no tenant); processed by the worker.</summary>
public class WhatsAppLiveBroadcastJob : ModelBase
{
    public string TemplatesJson { get; private set; } = "[]";
    public string UserIdsJson { get; private set; } = "[]";
    public string AccessGroupsJson { get; private set; } = "[]";
    public string EventName { get; private set; } = "";
    public string EventDate { get; private set; } = "";
    public string EventTime { get; private set; } = "";
    public string LiveUrl { get; private set; } = "";
    public DateTime ScheduledAtUtc { get; private set; }
    public WhatsAppLiveBroadcastStatus Status { get; private set; }
    public int Targeted { get; private set; }
    public int Sent { get; private set; }
    public int Skipped { get; private set; }
    public int Failed { get; private set; }
    public string? Detail { get; private set; }
    public DateTime? ProcessedAtUtc { get; private set; }

    private WhatsAppLiveBroadcastJob()
    {
    }

    public static WhatsAppLiveBroadcastJob Schedule(
        string templatesJson,
        string userIdsJson,
        string accessGroupsJson,
        string eventName,
        string eventDate,
        string eventTime,
        string liveUrl,
        DateTime scheduledAtUtc,
        int targeted) => new()
    {
        TemplatesJson = templatesJson,
        UserIdsJson = userIdsJson,
        AccessGroupsJson = accessGroupsJson,
        EventName = eventName,
        EventDate = eventDate,
        EventTime = eventTime,
        LiveUrl = liveUrl,
        ScheduledAtUtc = DateTime.SpecifyKind(scheduledAtUtc, DateTimeKind.Utc),
        Status = WhatsAppLiveBroadcastStatus.Scheduled,
        Targeted = targeted,
    };

    public void MarkSending()
    {
        if (Status != WhatsAppLiveBroadcastStatus.Scheduled)
            throw new ValidationException("status", "Só dá para enviar o que ainda está agendado.");
        Status = WhatsAppLiveBroadcastStatus.Sending;
    }

    public void MarkSent(int sent, int skipped, int failed, string? detail)
    {
        if (Status != WhatsAppLiveBroadcastStatus.Sending)
            throw new ValidationException("status", "Envio fora de ordem.");
        Sent = sent;
        Skipped = skipped;
        Failed = failed;
        Detail = detail;
        ProcessedAtUtc = DateTime.UtcNow;
        Status = failed > 0 && sent == 0
            ? WhatsAppLiveBroadcastStatus.Failed
            : WhatsAppLiveBroadcastStatus.Sent;
    }

    public void MarkFailed(string detail)
    {
        Detail = detail;
        ProcessedAtUtc = DateTime.UtcNow;
        Status = WhatsAppLiveBroadcastStatus.Failed;
    }

    public void Cancel()
    {
        if (Status != WhatsAppLiveBroadcastStatus.Scheduled)
            throw new ValidationException("status", "Só cancela o que ainda está na fila.");
        Status = WhatsAppLiveBroadcastStatus.Cancelled;
        ProcessedAtUtc = DateTime.UtcNow;
    }
}
