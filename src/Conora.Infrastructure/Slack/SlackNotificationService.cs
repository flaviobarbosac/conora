using System.Net.Http.Json;
using System.Text.Json;
using Conora.Domain.Ports;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Conora.Infrastructure.Slack;

public sealed class SlackNotificationService : ISlackNotifier
{
    private static readonly TimeZoneInfo Brazil = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "E. South America Standard Time" : "America/Sao_Paulo");

    private readonly HttpClient _http;
    private readonly SlackOptions _options;
    private readonly ILogger<SlackNotificationService> _logger;

    public SlackNotificationService(HttpClient http, IOptions<SlackOptions> options, ILogger<SlackNotificationService> logger)
    {
        _http = http;
        _options = options.Value;
        _logger = logger;
    }

    public bool IsConfigured => _options.IsReady;

    public async Task<bool> NotifyNewFeedbackAsync(SlackFeedbackNotice notice, CancellationToken ct)
    {
        if (!_options.IsReady)
        {
            _logger.LogInformation("Slack webhook is empty; skipped new-feedback notice for {User}.", notice.UserName);
            return false;
        }

        var when = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(notice.CreatedAtUtc, DateTimeKind.Utc), Brazil);
        var screen = string.IsNullOrWhiteSpace(notice.Route) ? notice.Module : $"{notice.Module} ({notice.Route})";
        var context = string.IsNullOrWhiteSpace(notice.Context) ? "sem contexto de tela" : notice.Context.Trim();
        var channel = string.IsNullOrWhiteSpace(_options.Channel) ? "canal do Conora" : _options.Channel.Trim();
        var open = string.IsNullOrWhiteSpace(notice.OpenUrl) ? "" : $"\nAbrir: {notice.OpenUrl.Trim()}";
        var text = $"""
            Novo feedback no Conora ({channel})
            Nome: {notice.UserName}
            Quando: {when:dd/MM/yyyy HH:mm}
            Módulo: {screen}
            Contexto: {context}
            Texto: {notice.Text}{open}
            """;

        return await PostAsync(text, "a new feedback", ct);
    }

    public async Task<bool> NotifyOnboardingIssueAsync(SlackOnboardingNotice notice, CancellationToken ct)
    {
        if (!_options.IsReady)
        {
            _logger.LogInformation("Slack webhook is empty; skipped onboarding notice for {User}.", notice.UserName);
            return false;
        }

        var channel = string.IsNullOrWhiteSpace(_options.Channel) ? "canal do Conora" : _options.Channel.Trim();
        var text = SlackTexts.OnboardingInterrupted(channel, notice.UserName, notice.Phase, notice.Error);
        return await PostAsync(text, "an onboarding issue", ct);
    }

    private async Task<bool> PostAsync(string text, string kind, CancellationToken ct)
    {
        using var response = await _http.PostAsJsonAsync(
            _options.WebhookUrl,
            new { text },
            new JsonSerializerOptions { PropertyNamingPolicy = null },
            ct);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("Slack webhook returned {StatusCode} for {Kind}.", (int)response.StatusCode, kind);
            return false;
        }

        return true;
    }
}

public static class SlackTexts
{
    public static string OnboardingInterrupted(string? channel, string? userName, string? phase, string? error)
    {
        var where = string.IsNullOrWhiteSpace(channel) ? "canal do Conora" : channel.Trim();
        var name = string.IsNullOrWhiteSpace(userName) ? "Sem nome" : userName.Trim();
        var step = string.IsNullOrWhiteSpace(phase) ? "Onboarding" : phase.Trim();
        var problem = string.IsNullOrWhiteSpace(error) ? "Erro nesta fase." : error.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return $"""
            Onboarding interrompido no Conora ({where})
            Nome: {name}
            Fase: {step}
            Erro: {problem}
            """;
    }
}
