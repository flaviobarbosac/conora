using System.Net;
using System.Text;
using System.Text.Json;
using Conora.Domain.Ports;
using Conora.Infrastructure.Ai;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Conora.UnitTests;

public class GeminiDocumentReadTests
{
    private static readonly GeminiDocumentPart Photo = new(new byte[] { 1, 2, 3 }, "image/jpeg");

    private static GeminiDocumentRequest Request(params string[] models)
        => new("system", "read", [Photo], """{"type":"object"}""", models);

    [Fact]
    public async Task Retired_model_falls_through_to_the_next_one()
    {
        var http = new Script(
            (HttpStatusCode.NotFound, """{"error":{"message":"model is no longer available"}}"""),
            (HttpStatusCode.OK, Candidate("""{"ok":true}""")));

        var reading = await Client(http).ReadDocumentAsync(Request("retired", "current"), CancellationToken.None);

        Assert.Equal(GeminiReadStatus.Ok, reading.Status);
        Assert.Equal("current", reading.Model);
        Assert.Equal(2, reading.Attempts);
        Assert.Equal("""{"ok":true}""", reading.Json);
        Assert.Contains("/models/retired:", http.Urls[0]);
        Assert.Contains("/models/current:", http.Urls[1]);
    }

    [Fact]
    public async Task Busy_provider_is_tried_again_on_the_same_model()
    {
        var http = new Script(
            (HttpStatusCode.ServiceUnavailable, """{"error":{"message":"overloaded"}}"""),
            (HttpStatusCode.OK, Candidate("""{"ok":true}""")));

        var reading = await Client(http).ReadDocumentAsync(Request("current", "spare"), CancellationToken.None);

        Assert.Equal(GeminiReadStatus.Ok, reading.Status);
        Assert.Equal("current", reading.Model);
        Assert.All(http.Urls, url => Assert.Contains("/models/current:", url));
    }

    [Fact]
    public async Task Every_model_gone_is_unavailable_and_says_why()
    {
        var http = new Script(
            (HttpStatusCode.NotFound, """{"error":{"message":"gone A"}}"""),
            (HttpStatusCode.NotFound, """{"error":{"message":"gone B"}}"""));

        var reading = await Client(http).ReadDocumentAsync(Request("a", "b"), CancellationToken.None);

        Assert.Equal(GeminiReadStatus.Unavailable, reading.Status);
        Assert.Null(reading.Json);
        Assert.Equal(404, reading.HttpStatus);
        Assert.Contains("gone B", reading.Detail);
    }

    [Fact]
    public async Task Rejected_key_stops_at_once()
    {
        var http = new Script((HttpStatusCode.Forbidden, """{"error":{"message":"API key not valid"}}"""));

        var reading = await Client(http).ReadDocumentAsync(Request("a", "b", "c"), CancellationToken.None);

        Assert.Equal(GeminiReadStatus.Unavailable, reading.Status);
        Assert.Single(http.Urls);
    }

    [Fact]
    public async Task Thinking_parts_are_skipped_and_answer_parts_are_joined()
    {
        const string body = """
            {"candidates":[{"finishReason":"STOP","content":{"parts":[
              {"thought":true,"text":"let me look at the total"},
              {"text":"{\"a\":"},{"text":"1}"}]}}]}
            """;
        var http = new Script((HttpStatusCode.OK, body));

        var reading = await Client(http).ReadDocumentAsync(Request("m"), CancellationToken.None);

        Assert.Equal("""{"a":1}""", reading.Json);
    }

    [Fact]
    public async Task Json_left_only_in_the_thought_is_still_the_answer()
    {
        const string body = """
            {"candidates":[{"finishReason":"STOP","content":{"parts":[
              {"thought":true,"text":"{\"merchantName\":\"Padaria\",\"amount\":23.9}"}]}}]}
            """;
        var http = new Script((HttpStatusCode.OK, body));

        var reading = await Client(http).ReadDocumentAsync(Request("m"), CancellationToken.None);

        Assert.Equal(GeminiReadStatus.Ok, reading.Status);
        Assert.Contains("Padaria", reading.Json);
        Assert.Contains("23.9", reading.Json);
    }

    [Fact]
    public async Task Blocked_or_empty_answer_is_rejected_after_trying_the_other_model()
    {
        var http = new Script(
            (HttpStatusCode.OK, """{"promptFeedback":{"blockReason":"OTHER"}}"""),
            (HttpStatusCode.OK, """{"candidates":[{"finishReason":"MAX_TOKENS","content":{"parts":[{"text":"{\"a\":"}]}}]}"""));

        var reading = await Client(http).ReadDocumentAsync(Request("a", "b"), CancellationToken.None);

        Assert.Equal(GeminiReadStatus.Rejected, reading.Status);
        Assert.Equal(2, http.Urls.Count);
    }

    [Fact]
    public async Task Request_carries_the_schema_and_asks_for_fine_detail_on_images_only()
    {
        var http = new Script((HttpStatusCode.OK, Candidate("{}")));
        var request = new GeminiDocumentRequest("system", "read",
            [Photo, new GeminiDocumentPart(new byte[] { 4 }, "application/pdf")],
            """{"type":"object","required":["a"]}""", ["m"], FineDetail: true);

        await Client(http).ReadDocumentAsync(request, CancellationToken.None);

        using var sent = JsonDocument.Parse(http.Bodies[0]);
        var config = sent.RootElement.GetProperty("generationConfig");
        Assert.Equal("application/json", config.GetProperty("responseMimeType").GetString());
        Assert.Equal("MINIMAL", config.GetProperty("thinkingConfig").GetProperty("thinkingLevel").GetString());
        Assert.Equal("a", config.GetProperty("responseJsonSchema").GetProperty("required")[0].GetString());
        var parts = sent.RootElement.GetProperty("contents")[0].GetProperty("parts");
        Assert.Equal("MEDIA_RESOLUTION_ULTRA_HIGH",
            parts[1].GetProperty("media_resolution").GetProperty("level").GetString());
        Assert.False(parts[2].TryGetProperty("media_resolution", out _));
        Assert.Equal("application/pdf", parts[2].GetProperty("inline_data").GetProperty("mime_type").GetString());
    }

    [Fact]
    public async Task Without_a_key_nothing_is_sent()
    {
        var http = new Script();
        var client = new GeminiClient(new HttpClient(http), new ConfigurationBuilder().Build(),
            NullLogger<GeminiClient>.Instance);

        var reading = await client.ReadDocumentAsync(Request("m"), CancellationToken.None);

        Assert.Equal(GeminiReadStatus.NotConfigured, reading.Status);
        Assert.Empty(http.Urls);
    }

    private static string Candidate(string text)
        => JsonSerializer.Serialize(new
        {
            candidates = new[] { new { finishReason = "STOP", content = new { parts = new[] { new { text } } } } }
        });

    private static GeminiClient Client(Script http)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Gemini:ApiKey"] = "test-key" })
            .Build();
        return new GeminiClient(new HttpClient(http), configuration, NullLogger<GeminiClient>.Instance);
    }

    private sealed class Script(params (HttpStatusCode Status, string Body)[] answers) : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode Status, string Body)> _answers = new(answers);

        public List<string> Urls { get; } = [];
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Urls.Add(request.RequestUri!.ToString());
            Bodies.Add(await request.Content!.ReadAsStringAsync(ct));
            var (status, body) = _answers.Dequeue();
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
