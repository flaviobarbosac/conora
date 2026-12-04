// Measures the receipt reader against a folder of samples with known answers.
//
//   python tools/receipt-eval/make_samples.py
//   GEMINI_KEY=... dotnet run --project tools/receipt-eval -- artifacts/receipt-eval [--models a,b] [--second c] [--baseline model]
//
// The folder needs an expected.json: { "file.jpg": { names: [...], cnpj, amount, date, paid } }.
// Real photos can be added to the same folder; add their answers to expected.json.
using System.Globalization;
using System.Text;
using System.Text.Json;
using Conora.Domain;
using Conora.Domain.Ports;
using Conora.Infrastructure.Ai;
using Conora.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;

var folder = args.FirstOrDefault(a => !a.StartsWith("--")) ?? "artifacts/receipt-eval";
string? Option(string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

var settings = new Dictionary<string, string?>
{
    ["Gemini:ApiKey"] = Environment.GetEnvironmentVariable("GEMINI_KEY"),
    ["Gemini:ReceiptModels"] = Option("--models"),
    ["Gemini:ReceiptSecondModel"] = Option("--second")
};
var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
var gemini = new GeminiClient(http, configuration, NullLogger<GeminiClient>.Instance);
if (!gemini.IsConfigured)
{
    Console.Error.WriteLine("Set GEMINI_KEY.");
    return 2;
}

var reader = new ReceiptReader(gemini, configuration, NullLogger<ReceiptReader>.Instance);
var baseline = Option("--baseline");
var expected = JsonSerializer.Deserialize<Dictionary<string, Truth>>(
    File.ReadAllText(Path.Combine(folder, "expected.json")),
    new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

var totals = new int[5];
var complete = 0;
var allRight = 0;
long elapsed = 0;
Console.WriteLine($"{"sample",-28} {"name",-5}{"cnpj",-5}{"valor",-6}{"data",-5}{"pago",-5} {"ms",6}  detail");
foreach (var (file, truth) in expected.OrderBy(e => e.Key))
{
    var bytes = File.ReadAllBytes(Path.Combine(folder, file));
    var reading = baseline is null
        ? await reader.ReadAsync(bytes, CancellationToken.None)
        : await Baseline.ReadAsync(baseline, bytes);

    var checks = new[]
    {
        truth.Names.Any(n => Same(n, reading.Name)),
        truth.Cnpj == reading.Cnpj,
        truth.Amount == reading.Amount,
        truth.Date == reading.OccurredAt?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        truth.Paid == reading.Paid
    };
    for (var i = 0; i < checks.Length; i++)
        totals[i] += checks[i] ? 1 : 0;
    if (reading.HasRequired)
        complete++;
    if (checks.All(c => c))
        allRight++;
    elapsed += reading.ElapsedMs;

    var wrong = new StringBuilder();
    if (!checks[0]) wrong.Append($" name='{reading.Name}'");
    if (!checks[1]) wrong.Append($" cnpj={reading.Cnpj ?? "null"}");
    if (!checks[2]) wrong.Append($" valor={reading.Amount?.ToString(CultureInfo.InvariantCulture) ?? "null"}");
    if (!checks[3]) wrong.Append($" data={reading.OccurredAt?.ToString("yyyy-MM-dd") ?? "null"}");
    if (!checks[4]) wrong.Append($" pago={reading.Paid?.ToString() ?? "null"}");
    Console.WriteLine(
        $"{file,-28} {Mark(checks[0]),-5}{Mark(checks[1]),-5}{Mark(checks[2]),-6}{Mark(checks[3]),-5}{Mark(checks[4]),-5} " +
        $"{reading.ElapsedMs,6}  {reading.Outcome} {reading.Model} p{reading.Passes}{wrong} {reading.Detail}");
}

var n = expected.Count;
Console.WriteLine();
Console.WriteLine($"samples {n} | name {totals[0]}/{n} | cnpj {totals[1]}/{n} | valor {totals[2]}/{n} | data {totals[3]}/{n} | pago {totals[4]}/{n}");
Console.WriteLine($"nome+valor+data lidos: {complete}/{n} | tudo certo: {allRight}/{n} | tempo medio {elapsed / Math.Max(1, n)} ms");
return 0;

static string Mark(bool ok) => ok ? "ok" : "X";

static bool Same(string expected, string? actual)
{
    if (string.IsNullOrWhiteSpace(actual))
        return false;
    var a = Fold(expected);
    var b = Fold(actual);
    return b.Contains(a) || a.Contains(b);
}

static string Fold(string text)
{
    var chars = text.Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(c));
    return new string(chars.ToArray()).ToUpperInvariant();
}

internal sealed record Truth(string[] Names, string? Cnpj, decimal? Amount, string? Date, bool? Paid);

/// <summary>The reader as it was before this change (prompt, 1600 px shrink, strict parse), on a model that still answers.</summary>
internal static class Baseline
{
    private const string System =
        "Você lê documentos financeiros brasileiros. A regra definitiva é: " +
        "CUPOM FISCAL / NFC-e / SAT / nota de consumidor TEM valor pago (compra já paga); " +
        "BOLETO de cobrança NÃO tem valor pago (só valor a pagar / vencimento). " +
        "Responda estritamente em JSON: " +
        "{\"hasPaidAmount\":true|false|null," +
        "\"cnpj\":\"somente dígitos ou null\",\"name\":\"razão social, nome fantasia ou beneficiário\"," +
        "\"amount\":número ou null,\"date\":\"yyyy-MM-dd ou null\",\"rawText\":\"trecho útil\"}. " +
        "hasPaidAmount=true se houver indício de valor já pago (valor pago, total pago, valor total da compra, NFC-e/SAT). " +
        "hasPaidAmount=false se for boleto/cobrança sem pagamento (linha digitável, código de barras de boleto, " +
        "beneficiário/pagador, valor do documento a pagar, vencimento). " +
        "hasPaidAmount=null só se for impossível decidir. " +
        "Se hasPaidAmount=false (boleto), date é a data de VENCIMENTO. " +
        "Se hasPaidAmount=true (cupom), date é a data da compra/emissão. " +
        "amount é o valor numérico do documento. Se não houver CNPJ, cnpj=null. " +
        "rawText deve incluir a linha digitável ou o código de barras inteiro, com os dígitos, quando o documento tiver.";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(45) };

    public static async Task<ReceiptReading> ReadAsync(string model, byte[] bytes)
    {
        var (shrunk, mime) = Shrink(bytes);
        // Same request the old code sent: JSON mode without a schema, temperature 0.1, first text part only.
        var clock = global::System.Diagnostics.Stopwatch.StartNew();
        var body = new
        {
            systemInstruction = new { parts = new[] { new { text = System } } },
            contents = new[]
            {
                new
                {
                    role = "user",
                    parts = new object[]
                    {
                        new { text = "Há valor pago? Extraia os dados." },
                        new { inline_data = new { mime_type = mime, data = Convert.ToBase64String(shrunk) } }
                    }
                }
            },
            generationConfig = new { responseMimeType = "application/json", temperature = 0.1 }
        };
        string? json = null;
        string? detail = null;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post,
                $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent")
            {
                Content = global::System.Net.Http.Json.JsonContent.Create(body)
            };
            request.Headers.Add("x-goog-api-key", Environment.GetEnvironmentVariable("GEMINI_KEY"));
            using var response = await Http.SendAsync(request);
            if (response.IsSuccessStatusCode)
            {
                using var envelope = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                json = envelope.RootElement.GetProperty("candidates")[0].GetProperty("content")
                    .GetProperty("parts")[0].GetProperty("text").GetString();
            }
            else
            {
                detail = $"http {(int)response.StatusCode}";
            }
        }
        catch (Exception ex)
        {
            detail = ex.GetType().Name;
        }

        var answer = new { Json = json };
        var empty = new ReceiptReading(ReceiptReadOutcome.Partial, null, null, null, null, null, null, null,
            model, 1, 1, clock.ElapsedMilliseconds, detail);
        if (answer.Json is null)
            return empty;

        try
        {
            using var doc = JsonDocument.Parse(answer.Json);
            var root = doc.RootElement;
            bool? paid = root.TryGetProperty("hasPaidAmount", out var p)
                ? p.ValueKind == JsonValueKind.True ? true : p.ValueKind == JsonValueKind.False ? false : null
                : null;
            var cnpj = root.TryGetProperty("cnpj", out var c) && c.ValueKind != JsonValueKind.Null ? c.GetString() : null;
            var name = root.TryGetProperty("name", out var n) ? n.GetString() : null;
            decimal? amount = root.TryGetProperty("amount", out var a) && a.ValueKind == JsonValueKind.Number
                                                                         && a.TryGetDecimal(out var amt) ? amt : null;
            DateTime? date = root.TryGetProperty("date", out var d) && d.ValueKind == JsonValueKind.String
                             && DateTime.TryParse(d.GetString(), CultureInfo.InvariantCulture,
                                 DateTimeStyles.AssumeUniversal, out var dt) ? dt.Date : null;
            var raw = root.TryGetProperty("rawText", out var r) ? r.GetString() : null;

            if (cnpj is not null && !BrazilianCnpj.TryNormalize(cnpj, out cnpj))
                cnpj = null;
            if (cnpj is null && BrazilianCnpj.TryExtract(raw, out var fromText))
                cnpj = fromText;
            amount = amount is > 0 and <= 99_999_999.99m ? decimal.Round(amount.Value, 2) : null;
            if (BoletoAmountParser.TryParse(raw) is decimal fromDigits && fromDigits is > 0 and <= 99_999_999.99m)
                amount = fromDigits;

            return empty with
            {
                Paid = paid, Cnpj = cnpj, Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim(),
                Amount = amount, OccurredAt = date
            };
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            return empty with { Detail = "parse threw " + ex.GetType().Name };
        }
    }

    private static (byte[] Bytes, string Mime) Shrink(byte[] bytes)
    {
        var mime = ReceiptFile.MimeType(ReceiptFile.Sniff(bytes));
        using var bitmap = SKBitmap.Decode(bytes);
        if (bitmap is null)
            return (bytes, mime);
        var edge = Math.Max(bitmap.Width, bitmap.Height);
        if (edge <= 1600)
            return (bytes, mime);
        var scale = 1600 / (double)edge;
        using var resized = bitmap.Resize(
            new SKImageInfo((int)Math.Round(bitmap.Width * scale), (int)Math.Round(bitmap.Height * scale)),
            new SKSamplingOptions(SKFilterMode.Linear));
        using var image = SKImage.FromBitmap(resized);
        using var encoded = image.Encode(SKEncodedImageFormat.Jpeg, 80);
        return (encoded.ToArray(), "image/jpeg");
    }
}
