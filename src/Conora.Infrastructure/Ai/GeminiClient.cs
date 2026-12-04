using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Conora.Domain.Ports;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Conora.Infrastructure.Ai;

/// <summary>Server-side Gemini REST client. Without <c>Gemini:ApiKey</c> it reports itself as not configured.</summary>
public sealed class GeminiClient : IGeminiClient
{
    // gemini-2.5-flash was retired on 2026-12-01; this is the replacement Google names for it.
    private const string DefaultModel = "gemini-3.5-flash-lite";
    private const int AttemptsPerModel = 2;
    private static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(40);
    private static readonly TimeSpan ReadBudget = TimeSpan.FromSeconds(75);

    private readonly HttpClient _http;
    private readonly string? _apiKey;
    private readonly string _model;
    private readonly ILogger<GeminiClient> _logger;

    public GeminiClient(HttpClient http, IConfiguration configuration, ILogger<GeminiClient> logger)
    {
        _http = http;
        _logger = logger;
        _apiKey = configuration["Gemini:ApiKey"];
        _model = configuration["Gemini:Model"] is { Length: > 0 } model ? model : DefaultModel;
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_apiKey);

    public Task<string?> GenerateJsonAsync(string systemInstruction, string userPrompt, CancellationToken ct)
    {
        var body = new
        {
            systemInstruction = new { parts = new[] { new { text = systemInstruction } } },
            contents = new[] { new { role = "user", parts = new[] { new { text = userPrompt } } } },
            generationConfig = new { responseMimeType = "application/json", temperature = 0.3 }
        };
        return SendAsync(body, ct);
    }

    public async Task<GeminiDocumentReading> ReadDocumentAsync(GeminiDocumentRequest request, CancellationToken ct)
    {
        var clock = Stopwatch.StartNew();
        if (!IsConfigured)
            return new GeminiDocumentReading(GeminiReadStatus.NotConfigured, null, null, 0, null, "no api key", 0);

        var body = DocumentBody(request);
        var attempts = 0;
        int? lastStatus = null;
        string? lastDetail = null;
        var rejected = false;

        foreach (var model in request.Models.Where(m => !string.IsNullOrWhiteSpace(m)).Distinct())
        {
            for (var attempt = 1; attempt <= AttemptsPerModel; attempt++)
            {
                if (clock.Elapsed > ReadBudget)
                    break;

                attempts++;
                var result = await TryReadAsync(model, body, ct);
                lastStatus = result.HttpStatus ?? lastStatus;
                lastDetail = $"{model}: {result.Detail}";

                if (result.Json is not null)
                {
                    return new GeminiDocumentReading(
                        GeminiReadStatus.Ok, result.Json, model, attempts, result.HttpStatus, null, clock.ElapsedMilliseconds);
                }

                _logger.LogWarning(
                    "Gemini document read failed on {Model} (attempt {Attempt}): {Detail}", model, attempt, result.Detail);

                if (result.Fatal)
                {
                    return new GeminiDocumentReading(
                        GeminiReadStatus.Unavailable, null, model, attempts, lastStatus, lastDetail, clock.ElapsedMilliseconds);
                }

                rejected |= result.Rejected;
                if (!result.Transient)
                    break;

                if (attempt < AttemptsPerModel)
                    await Task.Delay(TimeSpan.FromSeconds(1.5 * attempt), ct);
            }
        }

        var status = rejected ? GeminiReadStatus.Rejected : GeminiReadStatus.Unavailable;
        _logger.LogError(
            "Gemini document read gave up after {Attempts} attempts: {Status} {Detail}", attempts, status, lastDetail);
        return new GeminiDocumentReading(status, null, null, attempts, lastStatus, lastDetail, clock.ElapsedMilliseconds);
    }

    private static object DocumentBody(GeminiDocumentRequest request)
    {
        var parts = new List<object> { new { text = request.UserPrompt } };
        foreach (var part in request.Parts)
        {
            var inline = new { mime_type = part.MimeType, data = Convert.ToBase64String(part.Bytes.Span) };
            // Per-part resolution is only for images; a PDF keeps its own text layer.
            parts.Add(request.FineDetail && part.MimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
                ? new { inline_data = inline, media_resolution = new { level = "MEDIA_RESOLUTION_ULTRA_HIGH" } }
                : new { inline_data = inline });
        }

        return new
        {
            systemInstruction = new { parts = new[] { new { text = request.SystemInstruction } } },
            contents = new[] { new { role = "user", parts } },
            generationConfig = new
            {
                responseMimeType = "application/json",
                responseJsonSchema = JsonNode.Parse(request.JsonSchema),
                temperature = 0,
                maxOutputTokens = 2048,
                mediaResolution = "MEDIA_RESOLUTION_HIGH",
                // A long thought eats the answer and the photo comes back with every field empty.
                thinkingConfig = new { thinkingLevel = "MINIMAL" }
            }
        };
    }

    private async Task<ReadAttempt> TryReadAsync(string model, object body, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(AttemptTimeout);
        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent")
            {
                Content = JsonContent.Create(body)
            };
            request.Headers.Add("x-goog-api-key", _apiKey);

            using var response = await _http.SendAsync(request, timeout.Token);
            var text = await response.Content.ReadAsStringAsync(timeout.Token);
            var code = (int)response.StatusCode;
            if (!response.IsSuccessStatusCode)
            {
                var detail = $"http {code} {Excerpt(ErrorMessage(text))}";
                return code switch
                {
                    // Key, billing or permission problem: no other model will fix it.
                    401 or 402 or 403 => new ReadAttempt(null, code, detail, Fatal: true),
                    408 or 429 or >= 500 => new ReadAttempt(null, code, detail, Transient: true),
                    // 404 = model retired; 400 = this model refused the request. Try the next model.
                    _ => new ReadAttempt(null, code, detail, Rejected: code == 400)
                };
            }

            var json = AnswerText(text, out var why);
            return json is null
                ? new ReadAttempt(null, code, why, Rejected: true)
                : new ReadAttempt(json, code, null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new ReadAttempt(null, null, "timeout", Transient: true);
        }
        catch (HttpRequestException ex)
        {
            return new ReadAttempt(null, null, $"network {Excerpt(ex.Message)}", Transient: true);
        }
        catch (JsonException ex)
        {
            return new ReadAttempt(null, null, $"bad response {Excerpt(ex.Message)}", Transient: true);
        }
    }

    /// <summary>Joins the answer parts, skipping the model's own thinking. Null when there is no answer.</summary>
    internal static string? AnswerText(string responseBody, out string why)
    {
        why = "empty answer";
        using var doc = JsonDocument.Parse(responseBody);
        var root = doc.RootElement;
        if (!root.TryGetProperty("candidates", out var candidates)
            || candidates.ValueKind != JsonValueKind.Array
            || candidates.GetArrayLength() == 0)
        {
            if (root.TryGetProperty("promptFeedback", out var feedback)
                && feedback.TryGetProperty("blockReason", out var block))
                why = $"blocked {block}";
            return null;
        }

        var candidate = candidates[0];
        var finish = candidate.TryGetProperty("finishReason", out var f) ? f.GetString() : null;
        var answer = new StringBuilder();
        var thought = new StringBuilder();
        if (candidate.TryGetProperty("content", out var content)
            && content.TryGetProperty("parts", out var parts)
            && parts.ValueKind == JsonValueKind.Array)
        {
            foreach (var part in parts.EnumerateArray())
            {
                if (!part.TryGetProperty("text", out var text) || text.ValueKind != JsonValueKind.String)
                    continue;
                var target = part.TryGetProperty("thought", out var thoughtFlag) && thoughtFlag.ValueKind == JsonValueKind.True
                    ? thought
                    : answer;
                target.Append(text.GetString());
            }
        }

        // The visible answer wins. A thought is used only when it is the JSON itself:
        // some models park the structured object there and leave the answer empty.
        var chosen = answer.Length > 0 ? answer.ToString() : CompleteJson(thought.ToString());
        if (string.IsNullOrWhiteSpace(chosen))
        {
            why = $"empty answer, finish {finish ?? "unknown"}";
            return null;
        }

        // A cut answer is not valid JSON; treat it as no answer so the next model gets a chance.
        if (finish is "MAX_TOKENS" && CompleteJson(chosen) is null)
        {
            why = "answer cut by token limit";
            return null;
        }

        return chosen;
    }

    /// <summary>The text when it is one complete JSON object, otherwise null.</summary>
    private static string? CompleteJson(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var trimmed = text.Trim();
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            var start = trimmed.IndexOf('\n');
            var end = trimmed.LastIndexOf("```", StringComparison.Ordinal);
            if (start < 0 || end <= start)
                return null;
            trimmed = trimmed[(start + 1)..end].Trim();
        }

        return trimmed.StartsWith('{') && trimmed.EndsWith('}') ? trimmed : null;
    }

    private static string ErrorMessage(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.TryGetProperty("error", out var error)
                   && error.TryGetProperty("message", out var message)
                ? message.GetString() ?? body
                : body;
        }
        catch (JsonException)
        {
            return body;
        }
    }

    private static string Excerpt(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "";
        var flat = text.ReplaceLineEndings(" ").Trim();
        return flat.Length <= 240 ? flat : flat[..240];
    }

    private readonly record struct ReadAttempt(
        string? Json,
        int? HttpStatus,
        string? Detail,
        bool Transient = false,
        bool Rejected = false,
        bool Fatal = false);

    public Task<string?> TranscribeAudioAsync(
        ReadOnlyMemory<byte> audioBytes,
        string mimeType,
        CancellationToken ct)
    {
        const string system =
            "Transcreva o áudio em português do Brasil. Responda somente com o texto falado, sem aspas nem comentários.";
        var body = new
        {
            systemInstruction = new { parts = new[] { new { text = system } } },
            contents = new[]
            {
                new
                {
                    role = "user",
                    parts = new object[]
                    {
                        new { text = "Transcreva:" },
                        new
                        {
                            inline_data = new
                            {
                                mime_type = string.IsNullOrWhiteSpace(mimeType) ? "audio/ogg" : mimeType,
                                data = Convert.ToBase64String(audioBytes.Span)
                            }
                        }
                    }
                }
            },
            generationConfig = new { temperature = 0.1 }
        };
        return SendAsync(body, ct);
    }

    public async Task<byte[]?> SpeakAsync(string text, string voiceName, string style, CancellationToken ct)
    {
        if (!IsConfigured)
            return null;

        var spoken = text.Trim();
        if (spoken.Length == 0)
            return null;
        if (spoken.Length > 400)
            spoken = spoken[..400];

        try
        {
            var wav = await RequestSpeechAsync(
                "gemini-3.8-flash-tts",
                SpeechBody(spoken, voiceName, style, wavModel: true),
                ct);
            wav ??= await RequestSpeechAsync(
                "gemini-2.5-flash-preview-tts",
                SpeechBody($"Fale com {style}: {spoken}", voiceName, style, wavModel: false),
                ct);
            return wav;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException
                                       or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            _logger.LogWarning(ex, "Falha ao gerar a voz");
            return null;
        }
    }

    private static object SpeechBody(string text, string voiceName, string style, bool wavModel)
    {
        if (wavModel)
        {
            return new
            {
                contents = new[]
                {
                    new
                    {
                        role = "user",
                        parts = new[]
                        {
                            new
                            {
                                text,
                                speech_metadata = new { style }
                            }
                        }
                    }
                },
                generationConfig = new
                {
                    responseModalities = new[] { "AUDIO" },
                    speechConfig = new { voiceConfig = new { voice = voiceName } }
                }
            };
        }

        return new
        {
            contents = new[]
            {
                new { role = "user", parts = new[] { new { text } } }
            },
            generationConfig = new
            {
                responseModalities = new[] { "AUDIO" },
                speechConfig = new { voiceConfig = new { prebuiltVoiceConfig = new { voiceName } } }
            }
        };
    }

    private async Task<byte[]?> RequestSpeechAsync(string model, object body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent")
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Add("x-goog-api-key", _apiKey);

        using var response = await _http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Gemini voz {Model} respondeu {StatusCode}", model, (int)response.StatusCode);
            return null;
        }

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var parts = doc.RootElement.GetProperty("candidates")[0].GetProperty("content").GetProperty("parts");
        foreach (var part in parts.EnumerateArray())
        {
            if (!part.TryGetProperty("inlineData", out var inline) && !part.TryGetProperty("inline_data", out inline))
                continue;
            var data = inline.GetProperty("data").GetString();
            if (string.IsNullOrWhiteSpace(data))
                continue;
            var bytes = Convert.FromBase64String(data);
            if (bytes.Length > 12
                && bytes[0] == (byte)'R' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F' && bytes[3] == (byte)'F')
                return bytes;

            var rate = 24000;
            if (inline.TryGetProperty("mimeType", out var mime) || inline.TryGetProperty("mime_type", out mime))
                rate = ReadSampleRate(mime.GetString()) ?? rate;
            return Wav(bytes, rate);
        }

        return null;
    }

    private static int? ReadSampleRate(string? mime)
    {
        if (string.IsNullOrWhiteSpace(mime))
            return null;
        var marker = "rate=";
        var index = mime.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
            return null;
        var raw = mime[(index + marker.Length)..];
        var end = raw.IndexOfAny([';', ' ']);
        if (end > 0)
            raw = raw[..end];
        return int.TryParse(raw, out var rate) && rate > 0 ? rate : null;
    }

    private static byte[] Wav(byte[] pcm, int sampleRate)
    {
        var dataLength = pcm.Length;
        var header = new byte[44];
        System.Text.Encoding.ASCII.GetBytes("RIFF").CopyTo(header, 0);
        BitConverter.GetBytes(36 + dataLength).CopyTo(header, 4);
        System.Text.Encoding.ASCII.GetBytes("WAVE").CopyTo(header, 8);
        System.Text.Encoding.ASCII.GetBytes("fmt ").CopyTo(header, 12);
        BitConverter.GetBytes(16).CopyTo(header, 16);
        BitConverter.GetBytes((short)1).CopyTo(header, 20);
        BitConverter.GetBytes((short)1).CopyTo(header, 22);
        BitConverter.GetBytes(sampleRate).CopyTo(header, 24);
        BitConverter.GetBytes(sampleRate * 2).CopyTo(header, 28);
        BitConverter.GetBytes((short)2).CopyTo(header, 32);
        BitConverter.GetBytes((short)16).CopyTo(header, 34);
        System.Text.Encoding.ASCII.GetBytes("data").CopyTo(header, 36);
        BitConverter.GetBytes(dataLength).CopyTo(header, 40);
        var wav = new byte[header.Length + pcm.Length];
        header.CopyTo(wav, 0);
        pcm.CopyTo(wav, header.Length);
        return wav;
    }

    private async Task<string?> SendAsync(object body, CancellationToken ct)
    {
        if (!IsConfigured)
            return null;

        try
        {
            using var response = await PostAsync(_model, body, ct);
            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync(ct);
                _logger.LogWarning(
                    "Gemini respondeu {StatusCode} em {Model}: {Detail}",
                    (int)response.StatusCode, _model, Excerpt(ErrorMessage(error)));

                // A retired model answers 404. Keep the assistant working on the default one.
                if (response.StatusCode != System.Net.HttpStatusCode.NotFound || _model == DefaultModel)
                    return null;

                using var retry = await PostAsync(DefaultModel, body, ct);
                if (!retry.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Gemini respondeu {StatusCode} em {Model}", (int)retry.StatusCode, DefaultModel);
                    return null;
                }

                return AnswerText(await retry.Content.ReadAsStringAsync(ct), out _);
            }

            return AnswerText(await response.Content.ReadAsStringAsync(ct), out _);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException
                                       or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            _logger.LogWarning(ex, "Falha ao chamar o Gemini");
            return null;
        }
    }

    private async Task<HttpResponseMessage> PostAsync(string model, object body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent")
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Add("x-goog-api-key", _apiKey);
        return await _http.SendAsync(request, ct);
    }
}
