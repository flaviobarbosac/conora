namespace Conora.Domain.Ports;

public interface IGeminiClient
{
    /// <summary>False when no Gemini:ApiKey is configured; the app keeps working without AI.</summary>
    bool IsConfigured { get; }

    /// <summary>Calls Gemini (server side only) and returns the raw JSON text, or null on any failure.</summary>
    Task<string?> GenerateJsonAsync(string systemInstruction, string userPrompt, CancellationToken ct);

    /// <summary>
    /// Reads one document (one or more images, or a PDF) into JSON that follows <c>JsonSchema</c>.
    /// Tries each model in order and retries transient failures; the result says why when nothing came back.
    /// </summary>
    Task<GeminiDocumentReading> ReadDocumentAsync(GeminiDocumentRequest request, CancellationToken ct);

    /// <summary>Spoken reply as a WAV clip, or null when speech is unavailable.</summary>
    /// <param name="style">Natural-language speaking style, e.g. the age the voice should sound.</param>
    Task<byte[]?> SpeakAsync(string text, string voiceName, string style, CancellationToken ct);

    /// <summary>Speech-to-text for WhatsApp voice notes. Returns plain transcript or null.</summary>
    Task<string?> TranscribeAudioAsync(
        ReadOnlyMemory<byte> audioBytes,
        string mimeType,
        CancellationToken ct);
}

/// <summary>One image or PDF sent to the model.</summary>
public sealed record GeminiDocumentPart(ReadOnlyMemory<byte> Bytes, string MimeType);

/// <param name="JsonSchema">JSON Schema (as text) the answer must follow.</param>
/// <param name="Models">Models to try, in order. The next one is used when a model is gone or keeps failing.</param>
/// <param name="FineDetail">Spends more image tokens per part; use for small print.</param>
public sealed record GeminiDocumentRequest(
    string SystemInstruction,
    string UserPrompt,
    IReadOnlyList<GeminiDocumentPart> Parts,
    string JsonSchema,
    IReadOnlyList<string> Models,
    bool FineDetail = false);

public enum GeminiReadStatus
{
    /// <summary>The model answered; <c>Json</c> is set.</summary>
    Ok,

    /// <summary>No API key.</summary>
    NotConfigured,

    /// <summary>The provider did not answer (quota, outage, timeout, model retired, bad key).</summary>
    Unavailable,

    /// <summary>The provider answered but refused or returned nothing for this file.</summary>
    Rejected
}

/// <param name="HttpStatus">Last HTTP status seen, when there was one.</param>
/// <param name="Detail">Short technical reason for logs and audit; never shown to the user.</param>
public sealed record GeminiDocumentReading(
    GeminiReadStatus Status,
    string? Json,
    string? Model,
    int Attempts,
    int? HttpStatus,
    string? Detail,
    long ElapsedMs);
