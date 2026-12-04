using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Conora.Domain.Ports;
using Conora.Services;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Conora.IntegrationTests;

/// <summary>Photo upload → reading → what the app sees, with the model replaced by a script.</summary>
public class ReceiptReadingTests : IClassFixture<ApiFactory>
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 16, 0x4A, 0x46, 0x49, 0x46, 0, 1, 1, 0, 0, 0];

    private const string Receipt = """
        {"documentType":"cupom_fiscal","paid":true,"merchantName":"Padaria Pão Dourado",
         "merchantCnpj":"11222333000181","amountText":"23,90","amount":23.90,
         "dateText":"28/11/2026 07:41","date":"2026-11-28","paymentCode":null,"legibility":"boa"}
        """;

    private readonly ApiFactory _factory;

    public ReceiptReadingTests(ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Clear_photo_arrives_with_supplier_cnpj_amount_and_date_ready_to_classify()
    {
        var client = await ClientAsync(new ScriptedGemini(Receipt), "111.444.777-35");

        var intake = await UploadAndWaitAsync(client, Jpeg, "image/jpeg");

        Assert.Equal("NeedsClassification", intake.GetProperty("status").GetString());
        Assert.Equal("Padaria Pão Dourado", intake.GetProperty("extractedName").GetString());
        Assert.Equal("11222333000181", intake.GetProperty("extractedCnpj").GetString());
        Assert.Equal(23.90m, intake.GetProperty("extractedAmount").GetDecimal());
        Assert.StartsWith("2026-11-28", intake.GetProperty("extractedOccurredAt").GetString());
        Assert.Equal(0, intake.GetProperty("missingRequired").GetArrayLength());
    }

    [Fact]
    public async Task Readable_photo_is_stored_on_the_expense_with_name_cnpj_amount_and_date()
    {
        // The model left the structured fields empty and only copied the print.
        const string json = """
            {"documentType":"cupom_fiscal","paid":true,"merchantName":null,"merchantCnpj":null,
             "amountText":null,"amount":null,"dateText":null,"date":null,"paymentCode":null,
             "printed":"MERCADO DO LESTE\nCNPJ: 45.678.901/0001-75\nVALOR PAGO R$ 23,90\n01/12/2026 07:41",
             "legibility":"parcial"}
            """;
        var client = await ClientAsync(new ScriptedGemini(json), "862.883.667-57");

        var intake = await UploadAndWaitAsync(client, Jpeg, "image/jpeg");
        Assert.Equal("MERCADO DO LESTE", intake.GetProperty("extractedName").GetString());
        Assert.Equal("45678901000175", intake.GetProperty("extractedCnpj").GetString());
        Assert.Equal(23.90m, intake.GetProperty("extractedAmount").GetDecimal());
        Assert.StartsWith("2026-12-01", intake.GetProperty("extractedOccurredAt").GetString());
        Assert.Equal(0, intake.GetProperty("missingRequired").GetArrayLength());

        // The chart is created when onboarding finishes. A new signup has no categories yet.
        using (var profile = await client.PutAsJsonAsync("/family/profile", new
        {
            Name = "Ana",
            Phone = "27999999999",
            Cep = "29000-000",
            Logradouro = "Rua A",
            Numero = "S/N",
            Bairro = "Centro",
            Municipio = "Vitória",
            Uf = "ES"
        }))
        {
            Assert.True(profile.IsSuccessStatusCode, await profile.Content.ReadAsStringAsync());
        }

        using (var onboarded = await client.PostAsync("/family/onboarding/complete", null))
        {
            Assert.True(onboarded.IsSuccessStatusCode, await onboarded.Content.ReadAsStringAsync());
        }

        var categories = await client.GetFromJsonAsync<JsonElement>("/receipts/categories");
        string? code = null;
        foreach (var category in categories.EnumerateArray())
        {
            if (category.GetProperty("code").GetString() is { Length: > 0 } value)
            {
                code = value;
                break;
            }
        }

        Assert.False(string.IsNullOrWhiteSpace(code));
        var id = intake.GetProperty("id").GetGuid();
        using (var classified = await client.PostAsJsonAsync($"/receipts/{id}/classify", new { categoryCode = code }))
        {
            var body = await classified.Content.ReadAsStringAsync();
            Assert.True(classified.IsSuccessStatusCode, body);
        }

        using var accountResponse = await client.PostAsJsonAsync("/accounts", new { Name = "Conta", Kind = 1 });
        var accountBody = await accountResponse.Content.ReadAsStringAsync();
        Assert.True(accountResponse.StatusCode == HttpStatusCode.Created, accountBody);
        var accountId = JsonDocument.Parse(accountBody).RootElement.GetProperty("id").GetGuid();

        // "recibo" is the camera file name. The lançamento must keep the supplier, not the file.
        using var confirmed = await client.PostAsJsonAsync($"/receipts/{id}/confirm", new
        {
            accountId,
            description = "recibo"
        });
        var confirmedBody = await confirmed.Content.ReadAsStringAsync();
        Assert.True(confirmed.IsSuccessStatusCode, confirmedBody);
        var entry = JsonDocument.Parse(confirmedBody).RootElement;
        Assert.Equal("MERCADO DO LESTE", entry.GetProperty("description").GetString());
        Assert.Equal(23.90m, entry.GetProperty("amount").GetDecimal());
        Assert.StartsWith("2026-12-01", entry.GetProperty("occurredAt").GetString());

        var saved = await client.GetFromJsonAsync<JsonElement>($"/receipts/{id}");
        Assert.Equal("Confirmed", saved.GetProperty("status").GetString());
        Assert.Equal("45678901000175", saved.GetProperty("extractedCnpj").GetString());
        Assert.NotEqual(JsonValueKind.Null, saved.GetProperty("supplierId").ValueKind);
    }

    [Fact]
    public async Task Reader_outage_fails_the_photo_with_a_message_that_does_not_blame_it()
    {
        var gemini = new ScriptedGemini(null);
        var client = await ClientAsync(gemini, "529.982.247-25");

        var intake = await UploadAndWaitAsync(client, Jpeg, "image/jpeg");

        Assert.Equal("Failed", intake.GetProperty("status").GetString());
        Assert.Equal(ReceiptPhotoCopy.ReaderUnavailable, intake.GetProperty("failureReason").GetString());
    }

    [Fact]
    public async Task Iphone_photo_labelled_as_jpeg_is_accepted_and_sent_to_the_reader_as_heic()
    {
        byte[] heic = [0, 0, 0, 24, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'h', (byte)'e', (byte)'i', (byte)'c',
            0, 0, 0, 0];
        var gemini = new ScriptedGemini(Receipt);
        var client = await ClientAsync(gemini, "390.533.447-05");

        var intake = await UploadAndWaitAsync(client, heic, "image/jpeg");

        Assert.Equal("NeedsClassification", intake.GetProperty("status").GetString());
        Assert.Equal("image/heic", gemini.Requests[0].Parts[0].MimeType);
    }

    [Fact]
    public async Task File_that_is_not_a_photo_is_refused_at_upload()
    {
        var client = await ClientAsync(new ScriptedGemini(Receipt), "153.509.460-56");

        using var response = await client.PostAsync("/receipts", Form("isto não é uma foto"u8.ToArray(), "image/jpeg"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("HEIC", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Worker_leaves_a_reading_in_progress_alone()
    {
        var gemini = new ScriptedGemini(Receipt) { Delay = TimeSpan.FromSeconds(2) };
        var factory = Factory(gemini);
        var client = await ClientAsync(factory, "714.593.642-95");

        using var created = await client.PostAsync("/receipts", Form(Jpeg, "image/jpeg"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        // What the worker does every 5 seconds, while the API is still reading.
        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<ReceiptIntakeService>();
            Assert.Equal(0, await service.ProcessPendingBatchAsync(10, CancellationToken.None));
        }

        var intake = await WaitAsync(client, id);
        Assert.Equal("NeedsClassification", intake.GetProperty("status").GetString());
        Assert.Single(gemini.Requests);
    }

    private WebApplicationFactoryAlias Factory(ScriptedGemini gemini)
        => new(_factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IGeminiClient>();
            services.AddSingleton<IGeminiClient>(gemini);
        })));

    private Task<HttpClient> ClientAsync(ScriptedGemini gemini, string cpf) => ClientAsync(Factory(gemini), cpf);

    private static async Task<HttpClient> ClientAsync(WebApplicationFactoryAlias factory, string cpf)
    {
        var client = factory.CreateClient();
        var register = await client.PostAsJsonAsync("/auth/register", new
        {
            Name = "Ana",
            Email = $"recibo-{Guid.NewGuid():N}@example.com",
            Cpf = cpf,
            Password = "senha-segura"
        });
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var auth = await register.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth.GetProperty("accessToken").GetString());
        return client;
    }

    private static MultipartFormDataContent Form(byte[] bytes, string contentType)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return new MultipartFormDataContent { { file, "file", "recibo.jpg" }, { new StringContent("App"), "channel" } };
    }

    private static async Task<JsonElement> UploadAndWaitAsync(HttpClient client, byte[] bytes, string contentType)
    {
        using var created = await client.PostAsync("/receipts", Form(bytes, contentType));
        var body = await created.Content.ReadAsStringAsync();
        Assert.True(created.StatusCode == HttpStatusCode.Created, body);
        return await WaitAsync(client, JsonDocument.Parse(body).RootElement.GetProperty("id").GetGuid());
    }

    private static async Task<JsonElement> WaitAsync(HttpClient client, Guid id)
    {
        for (var i = 0; i < 100; i++)
        {
            var intake = await client.GetFromJsonAsync<JsonElement>($"/receipts/{id}");
            if (intake.GetProperty("status").GetString() != "Processing")
                return intake;
            await Task.Delay(100);
        }

        throw new TimeoutException("The receipt was still being read after 10 seconds.");
    }

    /// <summary>Answers every reading with the same JSON; null means the provider is down.</summary>
    private sealed class ScriptedGemini(string? json) : IGeminiClient
    {
        public TimeSpan Delay { get; init; }

        public List<GeminiDocumentRequest> Requests { get; } = [];

        public bool IsConfigured => true;

        public async Task<GeminiDocumentReading> ReadDocumentAsync(GeminiDocumentRequest request, CancellationToken ct)
        {
            lock (Requests)
                Requests.Add(request);
            if (Delay > TimeSpan.Zero)
                await Task.Delay(Delay, ct);
            return json is null
                ? new GeminiDocumentReading(GeminiReadStatus.Unavailable, null, null, 2, 404, "model retired", 5)
                : new GeminiDocumentReading(GeminiReadStatus.Ok, json, "scripted", 1, 200, null, 5);
        }

        public Task<string?> GenerateJsonAsync(string systemInstruction, string userPrompt, CancellationToken ct)
            => Task.FromResult<string?>(null);

        public Task<byte[]?> SpeakAsync(string text, string voiceName, string style, CancellationToken ct)
            => Task.FromResult<byte[]?>(null);

        public Task<string?> TranscribeAudioAsync(ReadOnlyMemory<byte> audioBytes, string mimeType, CancellationToken ct)
            => Task.FromResult<string?>(null);
    }

    /// <summary>Short name for the factory with the scripted model in place.</summary>
    private sealed class WebApplicationFactoryAlias(
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> inner)
    {
        public IServiceProvider Services => inner.Services;

        public HttpClient CreateClient() => inner.CreateClient();
    }
}
