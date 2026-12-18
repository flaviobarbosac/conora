using Conora.Domain.Ports;
using Conora.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Conora.UnitTests;

public class ReceiptReaderTests
{
    private static readonly DateOnly Today = new(2026, 12, 4);
    private const string ValidCnpj = "11222333000181";

    private static string Answer(
        string type = "cupom_fiscal",
        string paid = "true",
        string name = "\"Padaria Pão Dourado\"",
        string cnpj = $"\"{ValidCnpj}\"",
        string amountText = "\"23,90\"",
        string amount = "23.90",
        string dateText = "\"28/11/26 07:41\"",
        string date = "\"2026-11-28\"",
        string code = "null",
        string legibility = "boa")
        => $$"""
            {"documentType":"{{type}}","paid":{{paid}},"merchantName":{{name}},"merchantCnpj":{{cnpj}},
             "amountText":{{amountText}},"amount":{{amount}},"dateText":{{dateText}},"date":{{date}},
             "paymentCode":{{code}},"legibility":"{{legibility}}"}
            """;

    [Fact]
    public void Clean_receipt_gives_supplier_cnpj_amount_and_date()
    {
        var reading = ReceiptReader.Interpret(Answer(), Today);

        Assert.Equal("Padaria Pão Dourado", reading.Name);
        Assert.Equal(ValidCnpj, reading.Cnpj);
        Assert.Equal(23.90m, reading.Amount);
        Assert.Equal(new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc), reading.OccurredAt);
        Assert.Equal(DateTimeKind.Utc, reading.OccurredAt!.Value.Kind);
        Assert.True(reading.Paid);
        Assert.True(reading.HasRequired);
    }

    [Fact]
    public void Readable_photo_keeps_the_four_fields_when_the_model_only_copied_the_print()
    {
        var json = """
            {"documentType":"cupom_fiscal","paid":true,"merchantName":null,"merchantCnpj":null,
             "amountText":null,"amount":null,"dateText":null,"date":null,"paymentCode":null,
             "printed":"PADARIA PAO DOURADO\nCNPJ: 11.222.333/0001-81\nVALOR PAGO R$ 23,90\n28/11/2026 07:41",
             "legibility":"parcial"}
            """;

        var reading = ReceiptReader.Interpret(json, Today);

        Assert.Equal("PADARIA PAO DOURADO", reading.Name);
        Assert.Equal(ValidCnpj, reading.Cnpj);
        Assert.Equal(23.90m, reading.Amount);
        Assert.Equal(new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc), reading.OccurredAt);
        Assert.True(reading.HasRequired);
    }

    [Fact]
    public void Readable_photo_keeps_the_four_fields_when_the_answer_is_fenced_and_uses_other_names()
    {
        var json = """
            ```json
            {"documentType":"cupom_fiscal","paid":true,"nome":"Padaria Pão Dourado","cnpj":"11.222.333/0001-81",
             "valor":"R$ 23,90","data":"28/11/2026 07:41","legibility":"boa"}
            ```
            """;

        var reading = ReceiptReader.Interpret(json, Today);

        Assert.Equal("Padaria Pão Dourado", reading.Name);
        Assert.Equal(ValidCnpj, reading.Cnpj);
        Assert.Equal(23.90m, reading.Amount);
        Assert.Equal(new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc), reading.OccurredAt);
        Assert.True(reading.HasRequired);
    }

    [Fact]
    public void Printed_lines_do_not_replace_a_total_with_an_item_or_the_access_key()
    {
        var key = "32261127419563000175650010004829131582746193";
        var json = $$"""
            {"documentType":"cupom_fiscal","paid":true,"merchantName":"Padaria Pão Dourado",
             "merchantCnpj":"{{ValidCnpj}}","amountText":"23,90","amount":23.90,
             "dateText":"28/11/2026","date":"2026-11-28","paymentCode":null,
             "printed":"ARROZ 28,90\n{{key}}\nVALOR TOTAL R$ 40,00\nVALOR PAGO R$ 23,90",
             "legibility":"boa"}
            """;

        var reading = ReceiptReader.Interpret(json, Today);

        Assert.Equal(23.90m, reading.Amount);
        Assert.Equal("Padaria Pão Dourado", reading.Name);
        Assert.Equal(ValidCnpj, reading.Cnpj);
    }

    [Theory]
    [InlineData("1.250,00", 1250.00)]
    [InlineData("R$ 23,90", 23.90)]
    [InlineData("1250.00", 1250.00)]
    [InlineData("23.9", 23.9)]
    [InlineData("1.250", 1250)]
    [InlineData("1,250.75", 1250.75)]
    [InlineData("12.345.678,90", 12345678.90)]
    [InlineData("350", 350)]
    public void Amounts_are_read_the_way_they_are_printed_in_brazil(string printed, double expected)
        => Assert.Equal((decimal)expected, ReceiptReader.ParseMoney(printed));

    [Fact]
    public void Printed_amount_wins_over_a_number_the_model_converted_wrong()
    {
        var reading = ReceiptReader.Interpret(Answer(amountText: "\"1.250,00\"", amount: "1.25"), Today);

        Assert.Equal(1250.00m, reading.Amount);
    }

    [Fact]
    public void Amount_sent_as_text_is_still_an_amount()
    {
        var reading = ReceiptReader.Interpret(Answer(amountText: "null", amount: "\"R$ 77,44\""), Today);

        Assert.Equal(77.44m, reading.Amount);
    }

    [Theory]
    [InlineData("2026-11-28", 2026, 11, 28)]
    [InlineData("03/12/2026", 2026, 12, 3)]
    [InlineData("28/11/26 07:41", 2026, 11, 28)]
    [InlineData("3 dez 2026, 09:15", 2026, 12, 3)]
    [InlineData("Vitória, 27 de novembro de 2026.", 2026, 11, 27)]
    [InlineData("30.11.2026 - 18:22", 2026, 11, 30)]
    public void Dates_are_read_day_first(string printed, int year, int month, int day)
        => Assert.Equal(new DateOnly(year, month, day), ReceiptReader.ParseDate(printed));

    [Fact]
    public void Day_and_month_swapped_by_the_model_are_put_back_from_the_printed_date()
    {
        // 03/12/2026 printed; the model answered March 12th.
        var reading = ReceiptReader.Interpret(Answer(dateText: "\"03/12/2026\"", date: "\"2026-03-12\""), Today);

        Assert.Equal(new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc), reading.OccurredAt);
    }

    [Fact]
    public void Purchase_dated_in_the_future_is_left_for_the_user_to_fill()
    {
        var reading = ReceiptReader.Interpret(Answer(dateText: "\"28/11/2027\"", date: "\"2027-11-28\""), Today);

        Assert.Null(reading.OccurredAt);
        Assert.False(reading.HasRequired);
    }

    [Fact]
    public void Bill_to_pay_may_fall_due_later()
    {
        var reading = ReceiptReader.Interpret(
            Answer(type: "boleto", paid: "false", dateText: "\"15/12/2026\"", date: "\"2026-12-15\""), Today);

        Assert.False(reading.Paid);
        Assert.Equal(new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc), reading.OccurredAt);
    }

    [Fact]
    public void Cnpj_sent_as_a_number_or_with_punctuation_is_accepted()
    {
        Assert.Equal(ValidCnpj, ReceiptReader.Interpret(Answer(cnpj: ValidCnpj), Today).Cnpj);
        Assert.Equal(ValidCnpj, ReceiptReader.Interpret(Answer(cnpj: "\"11.222.333/0001-81\""), Today).Cnpj);
    }

    [Fact]
    public void Cnpj_with_a_wrong_digit_is_dropped_and_the_rest_is_kept()
    {
        var reading = ReceiptReader.Interpret(Answer(cnpj: "\"11222333000182\""), Today);

        Assert.Null(reading.Cnpj);
        Assert.True(reading.HasRequired);
    }

    [Fact]
    public void Access_key_on_a_paid_receipt_never_becomes_the_amount()
    {
        // 44 digits that the boleto parser would read as R$ 1.956.300,01.
        var key = "\"32261127419563000175650010004829131582746193\"";

        var reading = ReceiptReader.Interpret(Answer(code: key), Today);

        Assert.Equal(23.90m, reading.Amount);
    }

    [Fact]
    public void Bill_to_pay_takes_its_amount_from_the_payment_line()
    {
        var reading = ReceiptReader.Interpret(
            Answer(type: "boleto", paid: "false", amountText: "\"1.320,00\"", amount: "1320.00",
                code: "\"34191.79001 01043.510047 91020.150008 7 12340000132050\""),
            Today);

        Assert.Equal(1320.50m, reading.Amount);
    }

    [Fact]
    public void Paid_bill_receipt_is_an_expense_even_when_the_model_left_paid_open()
    {
        var reading = ReceiptReader.Interpret(Answer(type: "comprovante_pagamento", paid: "null"), Today);

        Assert.True(reading.Paid);
    }

    [Fact]
    public void Answer_that_is_not_json_reads_as_nothing_instead_of_throwing()
    {
        var reading = ReceiptReader.Interpret("desculpe, não consegui", Today);

        Assert.False(reading.HasRequired);
        Assert.Null(reading.Name);
    }

    [Fact]
    public async Task Complete_first_reading_does_not_ask_the_second_model()
    {
        var gemini = new FakeGemini(Ok(Answer()));

        var reading = await Reader(gemini).ReadAsync(Jpeg, CancellationToken.None);

        Assert.Equal(ReceiptReadOutcome.Read, reading.Outcome);
        Assert.Equal(1, reading.Passes);
        Assert.Single(gemini.Requests);
        Assert.False(gemini.Requests[0].FineDetail);
    }

    [Fact]
    public async Task Missing_field_gets_a_second_look_with_more_detail_and_the_readings_are_merged()
    {
        var gemini = new FakeGemini(
            Ok(Answer(dateText: "null", date: "null", cnpj: "null", legibility: "parcial")),
            Ok(Answer(name: "null"), "strong"));

        var reading = await Reader(gemini).ReadAsync(Jpeg, CancellationToken.None);

        Assert.Equal(ReceiptReadOutcome.Read, reading.Outcome);
        Assert.Equal(2, reading.Passes);
        Assert.True(gemini.Requests[1].FineDetail);
        Assert.Equal("strong", gemini.Requests[1].Models[0]);
        Assert.Equal("Padaria Pão Dourado", reading.Name);
        Assert.Equal(ValidCnpj, reading.Cnpj);
        Assert.Equal(new DateTime(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc), reading.OccurredAt);
    }

    [Fact]
    public async Task Misread_cnpj_gets_a_second_look()
    {
        var gemini = new FakeGemini(Ok(Answer(cnpj: "\"11222333000182\"")), Ok(Answer(), "strong"));

        var reading = await Reader(gemini).ReadAsync(Jpeg, CancellationToken.None);

        Assert.Equal(2, reading.Passes);
        Assert.Equal(ValidCnpj, reading.Cnpj);
    }

    [Fact]
    public async Task Second_look_that_fails_keeps_the_first_reading()
    {
        var gemini = new FakeGemini(
            Ok(Answer(dateText: "null", date: "null")),
            new GeminiDocumentReading(GeminiReadStatus.Unavailable, null, null, 2, 503, "http 503", 10));

        var reading = await Reader(gemini).ReadAsync(Jpeg, CancellationToken.None);

        Assert.Equal(ReceiptReadOutcome.Partial, reading.Outcome);
        Assert.Equal("Padaria Pão Dourado", reading.Name);
        Assert.Equal(23.90m, reading.Amount);
    }

    [Fact]
    public async Task Provider_outage_is_reported_as_unavailable_not_as_a_bad_photo()
    {
        var gemini = new FakeGemini(
            new GeminiDocumentReading(GeminiReadStatus.Unavailable, null, null, 6, 404, "model retired", 900));

        var reading = await Reader(gemini).ReadAsync(Jpeg, CancellationToken.None);

        Assert.Equal(ReceiptReadOutcome.Unavailable, reading.Outcome);
        Assert.Contains("model retired", reading.Detail);
    }

    [Fact]
    public async Task File_that_is_not_a_photo_or_pdf_never_reaches_the_model()
    {
        var gemini = new FakeGemini();

        var reading = await Reader(gemini).ReadAsync("not an image at all"u8.ToArray(), CancellationToken.None);

        Assert.Equal(ReceiptReadOutcome.Unsupported, reading.Outcome);
        Assert.Empty(gemini.Requests);
    }

    [Fact]
    public async Task Photo_that_is_not_a_document_is_not_read_twice()
    {
        var gemini = new FakeGemini(Ok(Answer(type: "nao_e_documento", paid: "null", name: "null", cnpj: "null",
            amountText: "null", amount: "null", dateText: "null", date: "null", legibility: "ruim")));

        var reading = await Reader(gemini).ReadAsync(Jpeg, CancellationToken.None);

        Assert.Equal(ReceiptReadOutcome.Partial, reading.Outcome);
        Assert.Single(gemini.Requests);
    }

    [Fact]
    public async Task Models_come_from_configuration()
    {
        var gemini = new FakeGemini(Ok(Answer()));
        var reader = Reader(gemini, new Dictionary<string, string?>
        {
            ["Gemini:ReceiptModels"] = "fast-a, fast-b",
            ["Gemini:ReceiptSecondModel"] = "strong-c"
        });

        await reader.ReadAsync(Jpeg, CancellationToken.None);

        Assert.Equal(["fast-a", "fast-b"], gemini.Requests[0].Models);
    }

    // A header is enough: an undecodable JPEG goes to the reader as received.
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 16, 0x4A, 0x46, 0x49, 0x46, 0, 1, 1, 0];

    private static GeminiDocumentReading Ok(string json, string model = "fast")
        => new(GeminiReadStatus.Ok, json, model, 1, 200, null, 100);

    private static ReceiptReader Reader(FakeGemini gemini, Dictionary<string, string?>? settings = null)
    {
        settings ??= new Dictionary<string, string?> { ["Gemini:ReceiptSecondModel"] = "strong" };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new ReceiptReader(gemini, configuration, NullLogger<ReceiptReader>.Instance, new FixedClock());
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 4, 15, 0, 0, TimeSpan.Zero);
    }

    private sealed class FakeGemini(params GeminiDocumentReading[] answers) : IGeminiClient
    {
        private readonly Queue<GeminiDocumentReading> _answers = new(answers);

        public List<GeminiDocumentRequest> Requests { get; } = [];

        public bool IsConfigured => true;

        public Task<GeminiDocumentReading> ReadDocumentAsync(GeminiDocumentRequest request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(_answers.Dequeue());
        }

        public Task<string?> GenerateJsonAsync(string systemInstruction, string userPrompt, CancellationToken ct)
            => Task.FromResult<string?>(null);

        public Task<byte[]?> SpeakAsync(string text, string voiceName, string style, CancellationToken ct)
            => Task.FromResult<byte[]?>(null);

        public Task<string?> TranscribeAudioAsync(ReadOnlyMemory<byte> audioBytes, string mimeType, CancellationToken ct)
            => Task.FromResult<string?>(null);
    }
}
