using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Conora.Domain.Ports;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Conora.Infrastructure.WhatsApp;

/// <summary>Sends text replies through the Meta WhatsApp Cloud API when token and phone number id are set.</summary>
public sealed class CloudApiWhatsAppMessenger : IWhatsAppMessenger
{
    private readonly HttpClient _http;
    private readonly string? _token;
    private readonly string? _phoneNumberId;
    private readonly ILogger<CloudApiWhatsAppMessenger> _logger;

    public CloudApiWhatsAppMessenger(HttpClient http, IConfiguration configuration, ILogger<CloudApiWhatsAppMessenger> logger)
    {
        _http = http;
        _logger = logger;
        _token = configuration["WhatsApp:AccessToken"];
        _phoneNumberId = configuration["WhatsApp:PhoneNumberId"];
    }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_token) && !string.IsNullOrWhiteSpace(_phoneNumberId);

    public async Task<WhatsAppSendResult> SendTextAsync(string phoneE164, string text, CancellationToken ct)
    {
        if (!IsConfigured)
        {
            _logger.LogInformation("WhatsApp outbound skipped (not configured) for {Phone}: {Text}", phoneE164, text);
            return new WhatsAppSendResult(false, "WhatsApp não configurado.");
        }

        var to = Conora.Domain.Entities.WhatsAppLink.ToCloudDigits(phoneE164);
        if (to is null)
            return new WhatsAppSendResult(false, "Telefone inválido. Não foi possível montar o número com o código 55.");

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_phoneNumberId}/messages");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        request.Content = JsonContent.Create(new
        {
            messaging_product = "whatsapp",
            to,
            type = "text",
            text = new { body = text }
        });

        using var response = await _http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        var messageId = ReadMessageId(body);
        if (response.IsSuccessStatusCode && !string.IsNullOrWhiteSpace(messageId))
            return new WhatsAppSendResult(true, null, messageId);

        var detail = ReadFailure(body, (int)response.StatusCode);
        _logger.LogWarning("WhatsApp send failed for {Phone}: {Status} {Body}", phoneE164, (int)response.StatusCode, body);
        return new WhatsAppSendResult(false, detail);
    }

    public async Task<WhatsAppSendResult> SendTemplateAsync(
        string phoneE164,
        string templateName,
        IReadOnlyList<string> bodyParameters,
        string? buttonUrlSuffix,
        CancellationToken ct)
    {
        if (!IsConfigured)
            return new WhatsAppSendResult(false, "WhatsApp não configurado.");

        var to = Conora.Domain.Entities.WhatsAppLink.ToCloudDigits(phoneE164);
        if (to is null)
            return new WhatsAppSendResult(false, "Telefone inválido. Não foi possível montar o número com o código 55.");

        var components = new List<object>
        {
            new
            {
                type = "body",
                parameters = bodyParameters.Select(text => new { type = "text", text }).ToArray()
            }
        };
        if (!string.IsNullOrWhiteSpace(buttonUrlSuffix))
        {
            components.Add(new
            {
                type = "button",
                sub_type = "url",
                index = "0",
                parameters = new[] { new { type = "text", text = buttonUrlSuffix } }
            });
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_phoneNumberId}/messages");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        request.Content = JsonContent.Create(new
        {
            messaging_product = "whatsapp",
            to,
            type = "template",
            template = new
            {
                name = templateName,
                language = new { code = "pt_BR" },
                components
            }
        });

        using var response = await _http.SendAsync(request, ct);
        var body = await response.Content.ReadAsStringAsync(ct);
        var messageId = ReadMessageId(body);
        if (response.IsSuccessStatusCode && !string.IsNullOrWhiteSpace(messageId))
        {
            _logger.LogInformation(
                "WhatsApp template {Template} accepted for {Phone} from {PhoneNumberId}. Status {Status}. Parameters {Parameters}. MessageId {MessageId}. Body {Body}",
                templateName,
                to,
                _phoneNumberId,
                (int)response.StatusCode,
                string.Join(" | ", bodyParameters),
                messageId,
                body);
            return new WhatsAppSendResult(true, null, messageId);
        }

        var detail = ReadFailure(body, (int)response.StatusCode);
        _logger.LogWarning("WhatsApp template {Template} failed for {Phone}: {Status} {Body}", templateName, phoneE164, (int)response.StatusCode, body);
        return new WhatsAppSendResult(false, detail);
    }

    private static string ReadFailure(string body, int status)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var error))
            {
                var user = error.TryGetProperty("error_user_msg", out var userEl) ? userEl.GetString() : null;
                var message = error.TryGetProperty("message", out var messageEl) ? messageEl.GetString() : null;
                var text = string.IsNullOrWhiteSpace(user) ? message : user;
                if (!string.IsNullOrWhiteSpace(text))
                    return text.Length <= 280 ? text : text[..280];
            }
        }
        catch (JsonException)
        {
            // Fall through to the raw body.
        }

        if (string.IsNullOrWhiteSpace(body))
            return $"O WhatsApp recusou o envio ({status}).";
        return body.Length <= 280 ? body : body[..280];
    }

    private static string? ReadMessageId(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("messages", out var messages) || messages.GetArrayLength() == 0)
                return null;
            return messages[0].TryGetProperty("id", out var id) ? id.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task<(byte[] Bytes, string MimeType)?> DownloadMediaAsync(string mediaId, CancellationToken ct)
    {
        if (!IsConfigured || string.IsNullOrWhiteSpace(mediaId))
            return null;

        try
        {
            using var metaRequest = new HttpRequestMessage(HttpMethod.Get, mediaId);
            metaRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
            using var metaResponse = await _http.SendAsync(metaRequest, ct);
            if (!metaResponse.IsSuccessStatusCode)
            {
                _logger.LogWarning("WhatsApp media meta failed: {Status}", (int)metaResponse.StatusCode);
                return null;
            }

            using var metaDoc = await JsonDocument.ParseAsync(await metaResponse.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var url = metaDoc.RootElement.TryGetProperty("url", out var urlEl) ? urlEl.GetString() : null;
            var mime = metaDoc.RootElement.TryGetProperty("mime_type", out var mimeEl) ? mimeEl.GetString() : "image/jpeg";
            if (string.IsNullOrWhiteSpace(url))
                return null;

            using var fileRequest = new HttpRequestMessage(HttpMethod.Get, url);
            fileRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
            using var fileResponse = await _http.SendAsync(fileRequest, ct);
            if (!fileResponse.IsSuccessStatusCode)
            {
                _logger.LogWarning("WhatsApp media download failed: {Status}", (int)fileResponse.StatusCode);
                return null;
            }

            var bytes = await fileResponse.Content.ReadAsByteArrayAsync(ct);
            return (bytes, mime ?? "image/jpeg");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "WhatsApp media download error for {MediaId}", mediaId);
            return null;
        }
    }
}
