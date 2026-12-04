using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Conora.Domain;
using Conora.Domain.Ports;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Conora.Services;

public enum ReceiptReadOutcome
{
    /// <summary>Supplier, amount and date were read.</summary>
    Read,

    /// <summary>The document was read but something required is missing.</summary>
    Partial,

    /// <summary>The reading service did not answer. Nothing can be said about the photo.</summary>
    Unavailable,

    /// <summary>The file is not a photo or PDF the reader accepts.</summary>
    Unsupported
}

/// <param name="Paid">True for a purchase already paid, false for a bill still to pay, null when unknown.</param>
/// <param name="Detail">Technical trail for logs and audit; never shown to the user.</param>
public sealed record ReceiptReading(
    ReceiptReadOutcome Outcome,
    string? DocumentType,
    bool? Paid,
    string? Cnpj,
    string? Name,
    decimal? Amount,
    DateTime? OccurredAt,
    string? Legibility,
    string? Model,
    int Passes,
    int Attempts,
    long ElapsedMs,
    string? Detail)
{
    public bool HasRequired => !string.IsNullOrWhiteSpace(Name) && Amount is > 0 && OccurredAt is not null;
}

/// <summary>
/// Reads supplier, CNPJ, amount and date from a receipt photo or PDF.
/// A fast model reads first; when something required is missing or the CNPJ fails its check digits,
/// a stronger model reads again with more image detail and the two readings are merged.
/// </summary>
public sealed partial class ReceiptReader
{
    private static readonly string[] DefaultModels = ["gemini-3.5-flash-lite", "gemini-3.6-flash", "gemini-4-hydrogen"];
    private const string DefaultSecondModel = "gemini-3.8-flash";
    private const decimal MaxAmount = 99_999_999.99m;

    private const string Schema = """
        {
          "type": "object",
          "properties": {
            "documentType": {
              "type": "string",
              "enum": ["cupom_fiscal", "comprovante_cartao", "comprovante_pix", "comprovante_pagamento",
                       "boleto", "fatura_conta", "nota_servico", "recibo", "outro", "nao_e_documento"]
            },
            "paid": { "type": ["boolean", "null"] },
            "merchantName": { "type": ["string", "null"] },
            "merchantCnpj": { "type": ["string", "null"] },
            "amountText": { "type": ["string", "null"] },
            "amount": { "type": ["number", "null"] },
            "dateText": { "type": ["string", "null"] },
            "date": { "type": ["string", "null"] },
            "paymentCode": { "type": ["string", "null"] },
            "legibility": { "type": "string", "enum": ["boa", "parcial", "ruim"] }
          },
          "required": ["documentType", "paid", "merchantName", "merchantCnpj", "amountText", "amount",
                       "dateText", "date", "paymentCode", "legibility"]
        }
        """;

    private readonly IGeminiClient _gemini;
    private readonly ILogger<ReceiptReader> _logger;
    private readonly TimeProvider _clock;
    private readonly IReadOnlyList<string> _models;
    private readonly string _secondModel;

    public ReceiptReader(
        IGeminiClient gemini,
        IConfiguration configuration,
        ILogger<ReceiptReader> logger,
        TimeProvider? clock = null)
    {
        _gemini = gemini;
        _logger = logger;
        _clock = clock ?? TimeProvider.System;

        var configured = (configuration["Gemini:ReceiptModels"] ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        _models = configured.Length > 0 ? configured : DefaultModels;
        _secondModel = configuration["Gemini:ReceiptSecondModel"] is { Length: > 0 } second
            ? second.Trim()
            : DefaultSecondModel;
    }

    public bool IsConfigured => _gemini.IsConfigured;

    public async Task<ReceiptReading> ReadAsync(byte[] bytes, CancellationToken ct)
    {
        var kind = ReceiptFile.Sniff(bytes);
        if (kind == ReceiptFileKind.Unknown)
            return Empty(ReceiptReadOutcome.Unsupported, "unknown file type");

        var parts = ReceiptImagePrep.ForReading(bytes, kind)
            .Select(p => new GeminiDocumentPart(p.Bytes, p.MimeType))
            .ToList();
        var today = Today();
        var system = SystemPrompt(today);
        var prompt = parts.Count > 1
            ? $"As {parts.Count} imagens são pedaços seguidos do MESMO documento, na ordem de leitura, " +
              "com uma faixa repetida entre um pedaço e o próximo. Leia tudo como um documento só e extraia os dados."
            : "Extraia os dados deste documento.";

        var first = await _gemini.ReadDocumentAsync(
            new GeminiDocumentRequest(system, prompt, parts, Schema, _models), ct);
        if (first.Status != GeminiReadStatus.Ok || first.Json is null)
        {
            return Empty(ReceiptReadOutcome.Unavailable, $"{first.Status}: {first.Detail}") with
            {
                Attempts = first.Attempts,
                ElapsedMs = first.ElapsedMs
            };
        }

        var reading = Interpret(first.Json, today) with
        {
            Model = first.Model,
            Passes = 1,
            Attempts = first.Attempts,
            ElapsedMs = first.ElapsedMs
        };

        if (NeedsSecondLook(reading, first.Json))
        {
            var second = await _gemini.ReadDocumentAsync(
                new GeminiDocumentRequest(system, prompt, parts, Schema, SecondModels(first.Model), FineDetail: true), ct);
            if (second.Status == GeminiReadStatus.Ok && second.Json is not null)
            {
                reading = Merge(reading, Interpret(second.Json, today)) with
                {
                    Model = $"{first.Model}+{second.Model}",
                    Passes = 2,
                    Attempts = first.Attempts + second.Attempts,
                    ElapsedMs = first.ElapsedMs + second.ElapsedMs
                };
            }
            else
            {
                _logger.LogWarning("Receipt second look failed: {Status} {Detail}", second.Status, second.Detail);
                reading = reading with
                {
                    Attempts = first.Attempts + second.Attempts,
                    ElapsedMs = first.ElapsedMs + second.ElapsedMs,
                    Detail = $"second look {second.Status}: {second.Detail}"
                };
            }
        }

        return reading with { Outcome = reading.HasRequired ? ReceiptReadOutcome.Read : ReceiptReadOutcome.Partial };
    }

    private IReadOnlyList<string> SecondModels(string? firstModel)
    {
        // The stronger model first; the rest only keep the second look alive if that one is down.
        var list = new List<string> { _secondModel };
        list.AddRange(_models.Reverse().Where(m => m != firstModel && m != _secondModel));
        return list;
    }

    private static bool NeedsSecondLook(ReceiptReading reading, string json)
    {
        if (reading.DocumentType == "nao_e_documento")
            return false;
        if (!reading.HasRequired || reading.Legibility == "ruim")
            return true;
        // A CNPJ was printed but did not pass its check digits: one digit was misread.
        return reading.Cnpj is null && ReportedCnpj(json) is { Length: > 0 };
    }

    private static string? ReportedCnpj(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return Text(doc.RootElement, "merchantCnpj");
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static ReceiptReading Merge(ReceiptReading first, ReceiptReading second)
        => first with
        {
            DocumentType = second.DocumentType ?? first.DocumentType,
            Paid = second.Paid ?? first.Paid,
            Cnpj = second.Cnpj ?? first.Cnpj,
            Name = second.Name ?? first.Name,
            Amount = second.Amount ?? first.Amount,
            OccurredAt = second.OccurredAt ?? first.OccurredAt,
            Legibility = second.Legibility ?? first.Legibility
        };

    /// <summary>Turns the model answer into checked values. Anything that fails a check becomes null.</summary>
    internal static ReceiptReading Interpret(string json, DateOnly today)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return Empty(ReceiptReadOutcome.Partial, "answer is not JSON");
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return Empty(ReceiptReadOutcome.Partial, "answer is not an object");

            var type = Text(root, "documentType");
            bool? paid = root.TryGetProperty("paid", out var p)
                ? p.ValueKind switch
                {
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    _ => null
                }
                : null;
            // The document type settles it when the model left "paid" open.
            paid ??= type switch
            {
                "cupom_fiscal" or "comprovante_cartao" or "comprovante_pix" or "comprovante_pagamento"
                    or "nota_servico" or "recibo" => true,
                "boleto" or "fatura_conta" => false,
                _ => null
            };

            var name = CleanName(Text(root, "merchantName"));

            string? cnpj = null;
            var reported = Text(root, "merchantCnpj");
            if (!string.IsNullOrWhiteSpace(reported))
            {
                if (BrazilianCnpj.TryNormalize(reported, out var normalized))
                    cnpj = normalized;
                else if (BrazilianCnpj.TryExtract(reported, out var extracted))
                    cnpj = extracted;
            }

            var code = Text(root, "paymentCode");
            var amount = PickAmount(root, paid, code);
            var date = PickDate(root, paid, today);

            return new ReceiptReading(
                ReceiptReadOutcome.Partial,
                type,
                paid,
                cnpj,
                name,
                amount,
                date is DateOnly d ? DateTime.SpecifyKind(d.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc) : null,
                Text(root, "legibility"),
                Model: null,
                Passes: 0,
                Attempts: 0,
                ElapsedMs: 0,
                Detail: null);
        }
    }

    private static decimal? PickAmount(JsonElement root, bool? paid, string? paymentCode)
    {
        decimal? number = null;
        if (root.TryGetProperty("amount", out var a))
        {
            if (a.ValueKind == JsonValueKind.Number && a.TryGetDecimal(out var parsed))
                number = parsed;
            else if (a.ValueKind == JsonValueKind.String)
                number = ParseMoney(a.GetString());
        }

        // The amount as printed wins: converting "1.250,00" by hand is safer than trusting the model's number.
        var printed = ParseMoney(Text(root, "amountText"));
        var amount = printed ?? number;

        // A bill to pay carries its amount inside the payment code. A paid receipt does not:
        // the 44 digits on a cupom are the NFC-e access key, not a barcode.
        if (paid == false && BoletoAmountParser.TryParse(paymentCode) is decimal fromCode && fromCode > 0)
            amount = fromCode;

        return amount is > 0 and <= MaxAmount ? decimal.Round(amount.Value, 2) : null;
    }

    private static DateOnly? PickDate(JsonElement root, bool? paid, DateOnly today)
    {
        var iso = ParseDate(Text(root, "date"));
        var printed = ParseDate(Text(root, "dateText"));

        // A purchase cannot be in the future; a bill can fall due later.
        var latest = paid == false ? today.AddYears(2) : today.AddDays(1);
        var earliest = today.AddYears(-10);
        bool Plausible(DateOnly? d) => d is DateOnly value && value >= earliest && value <= latest;

        // The printed date is read day first, as it is written in Brazil.
        if (Plausible(printed))
            return printed;
        return Plausible(iso) ? iso : null;
    }

    /// <summary>Reads "1.250,00", "R$ 23,90", "1250.00" and "23.9". Null when it is not an amount.</summary>
    internal static decimal? ParseMoney(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var match = MoneyRegex().Match(text);
        if (!match.Success)
            return null;

        var raw = match.Value;
        var comma = raw.LastIndexOf(',');
        var dot = raw.LastIndexOf('.');
        string normalized;
        if (comma >= 0 && dot >= 0)
        {
            // The separator that comes last is the decimal one.
            normalized = comma > dot
                ? raw.Replace(".", "").Replace(',', '.')
                : raw.Replace(",", "");
        }
        else if (comma >= 0)
        {
            normalized = raw.Replace(',', '.');
        }
        else if (dot >= 0)
        {
            // "1.250" is a thousand separator; "23.90" and "23.9" are decimals.
            var decimals = raw.Length - dot - 1;
            normalized = decimals == 3 ? raw.Replace(".", "") : raw;
            if (decimals != 3 && raw.Count(c => c == '.') > 1)
                normalized = raw[..dot].Replace(".", "") + raw[dot..];
        }
        else
        {
            normalized = raw;
        }

        return decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }

    /// <summary>Reads yyyy-MM-dd, dd/MM/yyyy, dd/MM/yy, "27 de novembro de 2026" and "3 dez 2026".</summary>
    internal static DateOnly? ParseDate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var iso = IsoDateRegex().Match(text);
        if (iso.Success)
            return Build(iso.Groups[1].Value, iso.Groups[2].Value, iso.Groups[3].Value);

        var numeric = BrazilianDateRegex().Match(text);
        if (numeric.Success)
            return Build(numeric.Groups[3].Value, numeric.Groups[2].Value, numeric.Groups[1].Value);

        var written = WrittenDateRegex().Match(text.ToLowerInvariant());
        if (written.Success)
        {
            var month = Array.FindIndex(Months, m => written.Groups[2].Value.StartsWith(m, StringComparison.Ordinal)) + 1;
            if (month > 0)
                return Build(written.Groups[3].Value, month.ToString(CultureInfo.InvariantCulture), written.Groups[1].Value);
        }

        return null;
    }

    private static readonly string[] Months =
        ["jan", "fev", "mar", "abr", "mai", "jun", "jul", "ago", "set", "out", "nov", "dez"];

    private static DateOnly? Build(string year, string month, string day)
    {
        if (!int.TryParse(year, out var y) || !int.TryParse(month, out var m) || !int.TryParse(day, out var d))
            return null;
        if (y < 100)
            y += 2000;
        if (m is < 1 or > 12 || d < 1 || y is < 1900 or > 2200 || d > DateTime.DaysInMonth(y, m))
            return null;
        return new DateOnly(y, m, d);
    }

    private static string? CleanName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;
        var clean = SpacesRegex().Replace(name, " ").Trim();
        if (clean.Length == 0 || clean.Equals("null", StringComparison.OrdinalIgnoreCase))
            return null;
        return clean.Length > 120 ? clean[..120] : clean;
    }

    /// <summary>Text of a property whatever JSON type the model used for it.</summary>
    private static string? Text(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var value))
            return null;
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null
        };
    }

    private static ReceiptReading Empty(ReceiptReadOutcome outcome, string? detail)
        => new(outcome, null, null, null, null, null, null, null, null, 0, 0, 0, detail);

    private DateOnly Today()
    {
        var now = _clock.GetUtcNow();
        try
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
            return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return DateOnly.FromDateTime(now.AddHours(-3).DateTime);
        }
    }

    private static string SystemPrompt(DateOnly today) =>
        $$"""
        Você lê documentos financeiros brasileiros fotografados ou em PDF e devolve os dados para um lançamento
        de despesa. Hoje é {{today:dd/MM/yyyy}}. A foto pode estar torta, de lado, de cabeça para baixo, amassada,
        com sombra ou com a mesa aparecendo: leia o documento mesmo assim. Copie o que está impresso; nunca
        invente, complete ou deduza um dado que não aparece.

        documentType:
        - cupom_fiscal: cupom, NFC-e, SAT, DANFE, nota de consumidor de loja, mercado, posto, farmácia, restaurante.
        - comprovante_cartao: via do cliente da maquininha de cartão.
        - comprovante_pix: comprovante de Pix ou transferência feito no aplicativo do banco.
        - comprovante_pagamento: comprovante de que um boleto, conta ou fatura JÁ FOI PAGO.
        - boleto: boleto de cobrança ainda a pagar.
        - fatura_conta: conta de luz, água, telefone, internet, cartão ou outra fatura ainda a pagar.
        - nota_servico: nota fiscal de serviço (NFS-e).
        - recibo: recibo simples, escrito ou impresso.
        - outro: outro documento financeiro.
        - nao_e_documento: a imagem não mostra um documento financeiro.

        paid: true quando o dinheiro já saiu (cupom, maquininha, Pix, comprovante de pagamento, nota de serviço,
        recibo). false quando é uma cobrança ainda a pagar (boleto, fatura). Um comprovante de pagamento de boleto
        é paid=true, mesmo mostrando beneficiário, pagador, vencimento e linha digitável. null só se não der para saber.

        merchantName: quem RECEBEU o dinheiro. No cupom e na maquininha, o nome da loja (prefira o nome fantasia
        em destaque; se só houver razão social, use ela). No Pix, o nome do destinatário ("Para", "Destino",
        "Favorecido", "Recebedor"), nunca quem enviou. No boleto e no comprovante de pagamento, o beneficiário ou
        cedente, nunca o banco. Na nota de serviço, o prestador, nunca o tomador. Na fatura, a empresa que cobra.
        Nunca use o nome do cliente, consumidor, pagador ou do banco.

        merchantCnpj: os 14 dígitos do CNPJ de quem recebeu (o mesmo de merchantName), sem pontuação. Confira
        dígito por dígito. CPF não serve. CNPJ do consumidor, do tomador, do pagador ou do banco não serve.
        Se não houver CNPJ de quem recebeu, ou se estiver mascarado ou ilegível, null.

        amountText: o valor final pago ou a pagar, exatamente como está impresso (exemplo: "1.250,00").
        É o total DEPOIS de descontos e acréscimos: "VALOR A PAGAR", "TOTAL A PAGAR", "VALOR PAGO", "TOTAL".
        Não é o subtotal, o valor antes do desconto, o valor recebido em dinheiro, o troco, o desconto, o valor
        de um item nem os tributos. No restaurante, é o total com a taxa de serviço. No comprovante de pagamento,
        é o valor pago. No boleto e na fatura, é o valor do documento.
        amount: o mesmo valor como número, com ponto decimal (exemplo: 1250.00).

        dateText: a data exatamente como está impressa (exemplo: "28/11/26 07:41").
        Com paid=true é a data da compra, emissão ou pagamento. Com paid=false é a data de VENCIMENTO.
        No comprovante de pagamento é a data do pagamento, não o vencimento.
        date: a mesma data em yyyy-MM-dd. No Brasil o dia vem antes do mês: 03/12/2026 é 3 de dezembro.
        Ano com dois dígitos é 20xx.

        paymentCode: só para boleto e fatura ainda a pagar: a linha digitável ou o código de barras inteiro,
        só com os dígitos. Nos outros documentos, null. A chave de acesso da NFC-e não é paymentCode.

        legibility: "boa" se leu tudo com segurança; "parcial" se algum dado pedido está cortado, borrado ou
        ausente; "ruim" se quase nada dá para ler.

        Se um dado pedido não aparece ou não dá para ler com segurança, devolva null nele e preencha os outros.
        """;

    [GeneratedRegex(@"\d[\d.,]*\d|\d")]
    private static partial Regex MoneyRegex();

    [GeneratedRegex(@"(?<!\d)(\d{4})-(\d{1,2})-(\d{1,2})(?!\d)")]
    private static partial Regex IsoDateRegex();

    [GeneratedRegex(@"(?<!\d)(\d{1,2})[/.\-](\d{1,2})[/.\-](\d{4}|\d{2})(?!\d)")]
    private static partial Regex BrazilianDateRegex();

    [GeneratedRegex(@"(?<!\d)(\d{1,2})\s*(?:de\s+)?([a-zç]{3,9})\.?\s*(?:de\s+)?(\d{4})")]
    private static partial Regex WrittenDateRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpacesRegex();
}
