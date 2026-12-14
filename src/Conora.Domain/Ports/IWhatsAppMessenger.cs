namespace Conora.Domain.Ports;

public readonly record struct WhatsAppSendResult(bool Sent, string? Error, string? MessageId = null);

public interface IWhatsAppMessenger
{
    bool IsConfigured { get; }

    Task<WhatsAppSendResult> SendTextAsync(string phoneE164, string text, CancellationToken ct);

    /// <summary>Sends an approved template. Button suffix is only the path after the template's fixed URL.</summary>
    Task<WhatsAppSendResult> SendTemplateAsync(
        string phoneE164,
        string templateName,
        IReadOnlyList<string> bodyParameters,
        string? buttonUrlSuffix,
        CancellationToken ct);

    /// <summary>Downloads media bytes from Meta Cloud API by media id. Null when not configured or on failure.</summary>
    Task<(byte[] Bytes, string MimeType)?> DownloadMediaAsync(string mediaId, CancellationToken ct);
}
