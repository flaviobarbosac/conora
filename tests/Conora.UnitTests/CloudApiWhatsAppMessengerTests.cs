using System.Net;
using System.Text;
using System.Text.Json;
using Conora.Infrastructure.WhatsApp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Conora.UnitTests;

public class CloudApiWhatsAppMessengerTests
{
    [Fact]
    public async Task Web_signup_posts_the_validation_template()
    {
        string? body = null;
        var handler = new StubHandler(async request =>
        {
            body = request.Content is null ? null : await request.Content.ReadAsStringAsync();
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.EndsWith("/1099/messages", request.RequestUri!.AbsolutePath);
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"messages":[{"id":"wamid.TEST"}]}""",
                    Encoding.UTF8,
                    "application/json"),
            };
        });

        var messenger = Create("token", "1099", handler);
        var result = await messenger.SendTemplateAsync(
            "+55 (27) 99999-0000",
            "conora_validar_conta",
            ["483920"],
            "483920",
            CancellationToken.None);

        Assert.True(result.Sent);
        Assert.Null(result.Error);
        using var json = JsonDocument.Parse(body!);
        var root = json.RootElement;
        Assert.Equal("whatsapp", root.GetProperty("messaging_product").GetString());
        Assert.Equal("5527999990000", root.GetProperty("to").GetString());
        Assert.Equal("template", root.GetProperty("type").GetString());
        var template = root.GetProperty("template");
        Assert.Equal("conora_validar_conta", template.GetProperty("name").GetString());
        Assert.Equal("pt_BR", template.GetProperty("language").GetProperty("code").GetString());
        var components = template.GetProperty("components");
        Assert.Equal("body", components[0].GetProperty("type").GetString());
        Assert.Equal("483920", components[0].GetProperty("parameters")[0].GetProperty("text").GetString());
        var button = components[1];
        Assert.Equal("button", button.GetProperty("type").GetString());
        Assert.Equal("url", button.GetProperty("sub_type").GetString());
        Assert.Equal("0", button.GetProperty("index").GetString());
        Assert.Equal("483920", button.GetProperty("parameters")[0].GetProperty("text").GetString());
    }

    [Theory]
    [InlineData("5527999296013", "5527999296013")]
    [InlineData("27999296013", "5527999296013")]
    [InlineData("2733334444", "552733334444")]
    [InlineData("0027999296013", "5527999296013")]
    [InlineData("005527999296013", "5527999296013")]
    public async Task Number_is_normalized_to_country_code_before_meta(string raw, string expected)
    {
        string? body = null;
        var handler = new StubHandler(async request =>
        {
            body = request.Content is null ? null : await request.Content.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"messages":[{"id":"wamid.LOCAL"}]}""", Encoding.UTF8, "application/json"),
            };
        });

        var messenger = Create("token", "1099", handler);
        var result = await messenger.SendTemplateAsync(
            raw,
            "conora_live_lembrete",
            ["Flavio", "Live de teste", "19h"],
            "live/teste",
            CancellationToken.None);

        Assert.True(result.Sent);
        using var json = JsonDocument.Parse(body!);
        Assert.Equal(expected, json.RootElement.GetProperty("to").GetString());
    }

    [Theory]
    [InlineData("999")]
    [InlineData("000")]
    [InlineData("279999296013")]
    public async Task Number_that_cannot_take_the_country_code_is_blocked(string raw)
    {
        var called = false;
        var handler = new StubHandler(_ =>
        {
            called = true;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        var messenger = Create("token", "1099", handler);
        var result = await messenger.SendTemplateAsync(raw, "conora_live_lembrete", ["Flavio"], null, CancellationToken.None);

        Assert.False(called);
        Assert.False(result.Sent);
        Assert.Contains("55", result.Error);
    }

    [Fact]
    public async Task Local_number_receives_the_country_code_before_meta()
    {
        string? body = null;
        var handler = new StubHandler(async request =>
        {
            body = request.Content is null ? null : await request.Content.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"messages":[{"id":"wamid.LOCAL"}]}""", Encoding.UTF8, "application/json"),
            };
        });

        var messenger = Create("token", "1099", handler);
        var result = await messenger.SendTemplateAsync(
            "27992969013",
            "conora_live_lembrete",
            ["Flavio", "Live de teste", "19h"],
            "live/teste",
            CancellationToken.None);

        Assert.True(result.Sent);
        using var json = JsonDocument.Parse(body!);
        Assert.Equal("5527992969013", json.RootElement.GetProperty("to").GetString());
        Assert.Equal("conora_live_lembrete", json.RootElement.GetProperty("template").GetProperty("name").GetString());
    }

    [Fact]
    public async Task Short_number_is_rejected_before_meta()
    {
        var called = false;
        var handler = new StubHandler(_ =>
        {
            called = true;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        var messenger = Create("token", "1099", handler);
        var result = await messenger.SendTemplateAsync("999", "conora_live_lembrete", ["Flavio"], null, CancellationToken.None);

        Assert.False(called);
        Assert.False(result.Sent);
        Assert.Contains("inválido", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Missing_credentials_does_not_call_the_cloud_api()
    {
        var called = false;
        var handler = new StubHandler(_ =>
        {
            called = true;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });

        var messenger = Create(token: null, phoneNumberId: null, handler);
        var result = await messenger.SendTemplateAsync(
            "5527999990000",
            "conora_validar_conta",
            ["483920"],
            "483920",
            CancellationToken.None);

        Assert.False(called);
        Assert.False(result.Sent);
        Assert.Equal("WhatsApp não configurado.", result.Error);
    }

    private static CloudApiWhatsAppMessenger Create(string? token, string? phoneNumberId, StubHandler handler)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["WhatsApp:AccessToken"] = token,
                ["WhatsApp:PhoneNumberId"] = phoneNumberId,
            })
            .Build();
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://graph.facebook.com/v21.0/") };
        return new CloudApiWhatsAppMessenger(http, config, NullLogger<CloudApiWhatsAppMessenger>.Instance);
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, Task<HttpResponseMessage>> _send;

        public StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) => _send = send;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => _send(request);
    }
}
