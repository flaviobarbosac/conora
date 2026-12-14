using System.Text.Json;
using Conora.Domain.Entities;
using Conora.Domain.Ports;
using Microsoft.Extensions.Logging;

namespace Conora.Services;

public sealed class SesFeedbackService
{
    private readonly IEmailSuppressionStore _suppressions;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly SnsMessageVerifier _verifier;
    private readonly ILogger<SesFeedbackService> _logger;

    public SesFeedbackService(
        IEmailSuppressionStore suppressions,
        IHttpClientFactory httpClientFactory,
        SnsMessageVerifier verifier,
        ILogger<SesFeedbackService> logger)
    {
        _suppressions = suppressions;
        _httpClientFactory = httpClientFactory;
        _verifier = verifier;
        _logger = logger;
    }

    /// <summary>Returns false when the message is not an authentic SNS message from our topic.</summary>
    public async Task<bool> HandleSnsPayloadAsync(string body, CancellationToken ct)
    {
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        if (!await _verifier.IsAuthenticAsync(root, ct))
            return false;

        var type = root.GetProperty("Type").GetString();

        if (type is "SubscriptionConfirmation" or "UnsubscribeConfirmation")
        {
            var subscribeUrl = root.GetProperty("SubscribeURL").GetString();
            if (SnsMessageVerifier.IsSnsUrl(subscribeUrl))
            {
                var client = _httpClientFactory.CreateClient("ses-sns");
                using var response = await client.GetAsync(subscribeUrl, ct);
                _logger.LogInformation("SNS subscription confirmation HTTP {Status}", (int)response.StatusCode);
            }
            else
            {
                _logger.LogWarning("SNS subscription confirmation ignored: URL is not an SNS endpoint");
            }

            return true;
        }

        var messageJson = root.GetProperty("Message").GetString();
        if (!string.IsNullOrWhiteSpace(messageJson))
            await ApplySesNotificationAsync(messageJson, ct);

        return true;
    }

    private async Task ApplySesNotificationAsync(string messageJson, CancellationToken ct)
    {
        using var doc = JsonDocument.Parse(messageJson);
        var root = doc.RootElement;

        var notificationType = root.TryGetProperty("notificationType", out var nt) ? nt.GetString()
            : root.TryGetProperty("eventType", out var et) ? et.GetString()
            : null;

        var reason = notificationType?.ToUpperInvariant() switch
        {
            "BOUNCE" => "Bounce",
            "COMPLAINT" => "Complaint",
            _ => null
        };

        if (reason is null)
        {
            _logger.LogInformation("SES event ignored. Type={Type}", notificationType);
            return;
        }

        // A mailbox-full bounce still arrives after SES accepted the message. Store it so signup
        // can offer WhatsApp. Other transient bounces recover and stay off the list.
        if (reason == "Bounce" && IsMailboxFullBounce(root))
        {
            await StoreAsync(root, "Bounce", EmailSuppression.ReasonMailboxFull, ct);
            return;
        }

        if (reason == "Bounce" && !IsPermanentBounce(root))
        {
            _logger.LogInformation("SES transient bounce not suppressed. Destination={Destination}",
                string.Join(",", ExtractRecipients(root, reason)));
            return;
        }

        await StoreAsync(root, reason, reason, ct);
    }

    private async Task StoreAsync(JsonElement root, string recipientReason, string storedReason, CancellationToken ct)
    {
        var messageId = root.TryGetProperty("mail", out var mail)
            && mail.TryGetProperty("messageId", out var mid)
            ? mid.GetString()
            : null;

        foreach (var email in ExtractRecipients(root, recipientReason))
        {
            await _suppressions.UpsertAsync(email, storedReason, messageId, ct);
            _logger.LogWarning("E-mail suppressed from SES {Reason}: {Email}", storedReason, email);
        }
    }

    private static bool IsMailboxFullBounce(JsonElement root)
    {
        if (!root.TryGetProperty("bounce", out var bounce))
            return false;

        if (bounce.TryGetProperty("bounceSubType", out var subType)
            && string.Equals(subType.GetString(), "MailboxFull", StringComparison.OrdinalIgnoreCase))
            return true;

        if (!bounce.TryGetProperty("bouncedRecipients", out var recipients)
            || recipients.ValueKind != JsonValueKind.Array)
            return false;

        foreach (var item in recipients.EnumerateArray())
        {
            var status = item.TryGetProperty("status", out var statusNode) ? statusNode.GetString() : null;
            var diagnostic = item.TryGetProperty("diagnosticCode", out var diagnosticNode) ? diagnosticNode.GetString() : null;
            var text = $"{status} {diagnostic}";
            if (text.Contains("mailbox full", StringComparison.OrdinalIgnoreCase)
                || text.Contains("over quota", StringComparison.OrdinalIgnoreCase)
                || text.Contains("quota exceeded", StringComparison.OrdinalIgnoreCase)
                || text.Contains("inbox full", StringComparison.OrdinalIgnoreCase)
                || text.Contains("5.2.2", StringComparison.Ordinal)
                || text.Contains("4.2.2", StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    // A bounce without bounceType is treated as permanent to keep the previous, safer behavior.
    private static bool IsPermanentBounce(JsonElement root) =>
        !root.TryGetProperty("bounce", out var bounce)
        || !bounce.TryGetProperty("bounceType", out var type)
        || string.Equals(type.GetString(), "Permanent", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> ExtractRecipients(JsonElement root, string reason)
    {
        if (reason == "Bounce"
            && root.TryGetProperty("bounce", out var bounce)
            && bounce.TryGetProperty("bouncedRecipients", out var bounced)
            && bounced.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in bounced.EnumerateArray())
            {
                if (item.TryGetProperty("emailAddress", out var addr) && addr.GetString() is { Length: > 0 } email)
                    yield return email;
            }

            yield break;
        }

        if (reason == "Complaint"
            && root.TryGetProperty("complaint", out var complaint)
            && complaint.TryGetProperty("complainedRecipients", out var complained)
            && complained.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in complained.EnumerateArray())
            {
                if (item.TryGetProperty("emailAddress", out var addr) && addr.GetString() is { Length: > 0 } email)
                    yield return email;
            }

            yield break;
        }

        if (root.TryGetProperty("mail", out var mail)
            && mail.TryGetProperty("destination", out var dest)
            && dest.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in dest.EnumerateArray())
            {
                if (item.GetString() is { Length: > 0 } email)
                    yield return email;
            }
        }
    }
}
