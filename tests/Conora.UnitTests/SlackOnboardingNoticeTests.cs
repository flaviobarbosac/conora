using System.Net;
using System.Text.Json;
using Conora.Domain.Ports;
using Conora.Infrastructure.Slack;
using Conora.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Conora.UnitTests;

public class SlackOnboardingNoticeTests
{
    [Fact]
    public void Message_carries_name_phase_and_error_for_the_official_channel()
    {
        var text = SlackTexts.OnboardingInterrupted("#conora", "Ana Souza", "Seus dados", "Fechou sem terminar.");

        Assert.Equal(
            """
            Onboarding interrompido no Conora (#conora)
            Nome: Ana Souza
            Fase: Seus dados
            Erro: Fechou sem terminar.
            """,
            text);
    }

    [Theory]
    [InlineData("video", "Vídeo boas-vindas")]
    [InlineData("profile", "Seus dados")]
    [InlineData("diagnosis", "Diagnóstico")]
    [InlineData("instructions", "Instruções iniciais")]
    [InlineData("notifications", "Avisos no celular")]
    public void Labels_the_five_phases(string phase, string label)
    {
        Assert.True(OnboardingPhases.TryLabel(phase, out var found));
        Assert.Equal(label, found);
    }

    [Fact]
    public void Rejects_a_phase_outside_the_five()
    {
        Assert.False(OnboardingPhases.TryLabel("conta", out _));
        Assert.False(OnboardingPhases.TryLabel(" ", out _));
    }

    [Theory]
    [InlineData(400, HealthFailure.InvalidRequest)]
    [InlineData(400, HealthFailure.BusinessError)]
    [InlineData(401, HealthFailure.Unauthorized)]
    [InlineData(401, HealthFailure.InvalidToken)]
    [InlineData(403, HealthFailure.Forbidden)]
    [InlineData(404, "Recurso não encontrado")]
    [InlineData(409, "Mês fechado")]
    [InlineData(402, "Conta bloqueada")]
    public void Routine_outcomes_do_not_ask_for_an_engineering_fix(int status, string title)
    {
        Assert.False(HealthFailure.NeedsEngineeringCorrection(status, title));
        Assert.False(OnboardingAlert.ShouldPost(status, title));
    }

    [Theory]
    [InlineData(500, HealthFailure.Internal)]
    [InlineData(500, "outro")]
    [InlineData(503, "Google indisponível")]
    [InlineData(503, "Apple indisponível")]
    public void Server_failures_ask_for_an_engineering_fix(int status, string title)
    {
        Assert.True(HealthFailure.NeedsEngineeringCorrection(status, title));
        Assert.True(OnboardingAlert.ShouldPost(status, title));
    }

    [Theory]
    [InlineData("Video:stall:welcome", "Vídeo boas-vindas")]
    [InlineData("Video:stall:welcome-catchup", "Vídeo boas-vindas")]
    [InlineData("Video:stall:instructions", "Instruções iniciais")]
    [InlineData("Video:stall:video", "Vídeo boas-vindas")]
    public void Stuck_onboarding_video_is_a_correctable_error(string kind, string phase)
    {
        Assert.True(OnboardingAlert.TryVideoStall(kind, out var found, out var error));
        Assert.Equal(phase, found);
        Assert.Equal(OnboardingAlert.VideoStalled, error);
    }

    [Theory]
    [InlineData("Video:stall")]
    [InlineData("Video:yt153:welcome")]
    [InlineData("Video:proxy:instructions")]
    [InlineData("Video:noplay:welcome")]
    [InlineData("Navigate")]
    [InlineData("")]
    public void Other_journey_rows_are_not_a_stuck_video(string kind)
    {
        Assert.False(OnboardingAlert.TryVideoStall(kind, out _, out _));
    }

    [Fact]
    public async Task Posts_the_message_when_the_webhook_is_configured()
    {
        string? body = null;
        var handler = new CaptureHandler(async request =>
        {
            body = await request.Content!.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var service = Service(handler, "https://example.test/services/hook");

        var sent = await service.NotifyOnboardingIssueAsync(
            new SlackOnboardingNotice("Ana Souza", "Instruções iniciais", "Travou: vídeo travou."),
            CancellationToken.None);

        Assert.True(sent);
        using var json = JsonDocument.Parse(body);
        Assert.Equal(
            SlackTexts.OnboardingInterrupted("#conora", "Ana Souza", "Instruções iniciais", "Travou: vídeo travou."),
            json.RootElement.GetProperty("text").GetString());
    }

    [Fact]
    public async Task Skips_the_post_when_the_webhook_is_empty()
    {
        var called = false;
        var handler = new CaptureHandler(_ =>
        {
            called = true;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });
        var service = Service(handler, "");

        var sent = await service.NotifyOnboardingIssueAsync(
            new SlackOnboardingNotice("Ana Souza", "Diagnóstico", "Não foi possível gravar a jornada na conta."),
            CancellationToken.None);

        Assert.False(sent);
        Assert.False(called);
    }

    private static SlackNotificationService Service(HttpMessageHandler handler, string webhook)
    {
        var http = new HttpClient(handler);
        var options = Options.Create(new SlackOptions
        {
            WebhookUrl = webhook,
            Channel = "#conora",
        });
        return new SlackNotificationService(http, options, NullLogger<SlackNotificationService>.Instance);
    }

    private sealed class CaptureHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => send(request);
    }
}
