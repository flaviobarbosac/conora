using Conora.Domain.Catalog;
using Conora.Domain.Enums;
using Conora.Domain.Ports;
using Conora.Repository.Interface;
using Conora.Services;
using Conora.Services.Contracts;

namespace Conora.Api.Endpoints;

public static class ConsoleEndpoints
{
    public static IEndpointRouteBuilder MapConsoleEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/console/emails", (HttpContext http, EmailPreviewService service) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            return Results.Ok(service.List());
        }).WithTags("Console").RequireAuthorization();

        app.MapGet("/console/emails/{key}/preview", (string key, HttpContext http, EmailPreviewService service) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            var preview = service.Render(key);
            return preview is null ? Results.NotFound() : Results.Ok(preview);
        }).WithTags("Console").RequireAuthorization();

        app.MapPost("/console/emails/send", async (
            HttpContext http,
            ConsoleEmailSendRequest request,
            ConsoleEmailSendService service,
            CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            return Results.Ok(await service.SendAsync(request, ct));
        }).WithTags("Console").RequireAuthorization();

        app.MapPost("/console/emails/personalizado/preview", (
            HttpContext http,
            ConsoleCustomEmailPreviewRequest request,
            ConsoleEmailSendService service) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            var subject = (request.Subject ?? "").Trim();
            var message = (request.Message ?? "").Trim();
            if (subject.Length == 0 || message.Length == 0)
                return Results.BadRequest(new { title = "Informe assunto e mensagem." });

            return Results.Ok(service.PreviewCustom(subject, message, request.Name ?? "você"));
        }).WithTags("Console").RequireAuthorization();

        app.MapGet("/console/whatsapp/janela", async (
            Guid usuarioId,
            HttpContext http,
            ConsoleWhatsAppManualService service,
            CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            return Results.Ok(await service.WindowAsync(usuarioId, ct));
        }).WithTags("Console").RequireAuthorization();

        app.MapPost("/console/whatsapp/manual", async (
            HttpContext http,
            ConsoleWhatsAppManualRequest request,
            ConsoleWhatsAppManualService service,
            CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            return Results.Ok(await service.SendAsync(request, ct));
        }).WithTags("Console").RequireAuthorization();

        app.MapPost("/console/push/send", async (
            HttpContext http,
            ConsolePushSendRequest request,
            PushNotificationService service,
            CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            var title = string.IsNullOrWhiteSpace(request.Title) ? "Conora" : request.Title.Trim();
            var body = (request.Body ?? "").Trim();
            if (body.Length == 0)
                return Results.BadRequest(new { title = "Informe a mensagem." });

            var ids = (request.UserIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList();
            if (ids.Count == 0)
                return Results.BadRequest(new { title = "Escolha ao menos uma pessoa." });

            var result = await service.SendAsync(new SendPushRequest(title, body, null, ids), ct);
            var skipped = Math.Max(0, ids.Count - result.Attempted);
            // Attempted counts tokens, not people; report token-level outcome for the operator.
            return Results.Ok(new ConsoleSendResult(
                ids.Count,
                result.Succeeded,
                skipped,
                result.Failed,
                result.Detail ?? (result.Configured ? null : "FCM não configurado.")));
        }).WithTags("Console").RequireAuthorization();

        app.MapGet("/console/kpis", async (HttpContext http, ConsoleService service, CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            return Results.Ok(await service.GetAsync(ct));
        }).WithTags("Console").RequireAuthorization();

        app.MapGet("/console/hotmart-students", async (
            HttpContext http,
            HotmartCourseService service,
            string? email,
            string? name,
            string? status,
            DateTime? acquiredFrom,
            DateTime? acquiredTo,
            DateTime? releasedFrom,
            DateTime? releasedTo,
            int? page,
            int? pageSize,
            CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            var result = await service.ListStudentsAsync(
                email,
                name,
                status,
                NormalizeFrom(acquiredFrom),
                NormalizeTo(acquiredTo),
                NormalizeFrom(releasedFrom),
                NormalizeTo(releasedTo),
                page ?? 1,
                pageSize ?? 20,
                ct);
            return Results.Ok(result);
        }).WithTags("Console").RequireAuthorization();

        app.MapPost("/console/whatsapp/live/schedule", async (
            HttpContext http,
            ScheduleLiveBroadcastRequest request,
            WhatsAppLiveBroadcastService service,
            CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            return Results.Ok(await service.ScheduleAsync(request, ct));
        }).WithTags("Console").RequireAuthorization();

        app.MapGet("/console/whatsapp/live/jobs", async (
            HttpContext http,
            WhatsAppLiveBroadcastService service,
            CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            return Results.Ok(await service.ListAsync(ct));
        }).WithTags("Console").RequireAuthorization();

        app.MapPost("/console/whatsapp/live/jobs/{id:guid}/cancel", async (
            Guid id,
            HttpContext http,
            WhatsAppLiveBroadcastService service,
            CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            return Results.Ok(await service.CancelAsync(id, ct));
        }).WithTags("Console").RequireAuthorization();

        app.MapGet("/console/users/registered", async (
            HttpContext http,
            ConsoleAccessAdminService service,
            CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            return Results.Ok(await service.ListAsync(ct));
        }).WithTags("Console").RequireAuthorization();

        app.MapPost("/console/users/{id:guid}/grant", async (
            Guid id,
            SetAccessGrantRequest request,
            HttpContext http,
            ConsoleAccessAdminService service,
            CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            return Results.Ok(await service.SetGrantAsync(id, request.Indefinite, request.Until, ct));
        }).WithTags("Console").RequireAuthorization();

        app.MapPost("/console/users/{id:guid}/plan", async (
            Guid id,
            SetUserPlanRequest request,
            HttpContext http,
            ConsoleAccessAdminService service,
            CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            return Results.Ok(await service.AssignPlanAsync(id, request.Plan, ct));
        }).WithTags("Console").RequireAuthorization();

        app.MapGet("/console/abandonment", async (HttpContext http, ConsoleService service, CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            return Results.Ok(await service.ListAbandonmentAsync(ct));
        }).WithTags("Console").RequireAuthorization();

        app.MapPost("/journey", async (JourneyTrackRequest request, JourneyService service, CancellationToken ct) =>
        {
            await service.TrackAsync(request, ct);
            return Results.NoContent();
        }).WithTags("Journey").RequireAuthorization();

        app.MapPost("/console/slack/test", async (HttpContext http, ISlackNotifier slack, CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            var sent = await slack.NotifyNewFeedbackAsync(
                new SlackFeedbackNotice(
                    "Teste do Conora",
                    DateTime.UtcNow,
                    "Raio-X",
                    "/raio-x",
                    "Exemplo de contexto da tela.",
                    "Mensagem de teste do aviso no Slack."),
                ct);
            return Results.Ok(new { configured = slack.IsConfigured, sent });
        }).WithTags("Console").RequireAuthorization();

        var feedback = app.MapGroup("/console/feedback").WithTags("Console").RequireAuthorization();

        feedback.MapGet("/", async (
            HttpContext http,
            FeedbackService service,
            Guid? usuarioId,
            FeedbackStatus? status,
            DateTime? from,
            DateTime? to,
            string? modulo,
            int? nota,
            int? notaMin,
            int? take,
            CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            var items = await service.ListAdminAsync(
                usuarioId,
                status,
                NormalizeFrom(from),
                NormalizeTo(to),
                modulo,
                nota,
                notaMin,
                take ?? 200,
                ct);
            return Results.Ok(items);
        });

        feedback.MapGet("/usuarios", async (HttpContext http, FeedbackService service, CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            return Results.Ok(await service.ListAdminUsuariosAsync(ct));
        });

        feedback.MapGet("/{id:guid}", async (
            Guid id,
            HttpContext http,
            FeedbackService service,
            ITenantContext tenant,
            IUserRepository users,
            CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            var admin = await ResolveAdminAsync(tenant, users, ct);
            if (admin is null)
                return Results.Unauthorized();

            var detail = await service.GetAdminDetailAsync(id, admin.Value.Id, admin.Value.Nome, ct);
            return detail is null ? Results.NotFound() : Results.Ok(detail);
        });

        feedback.MapPut("/{id:guid}/resposta", async (
            Guid id,
            ReplyFeedbackRequest request,
            HttpContext http,
            FeedbackService service,
            ITenantContext tenant,
            IUserRepository users,
            CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            var admin = await ResolveAdminAsync(tenant, users, ct);
            if (admin is null)
                return Results.Unauthorized();

            var detail = await service.ReplyAdminAsync(id, admin.Value.Id, admin.Value.Nome, request, ct);
            return detail is null ? Results.NotFound() : Results.Ok(detail);
        });

        app.MapGet("/console/geo", async (HttpContext http, ConsoleGeoService service, CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            return Results.Ok(await service.ObterAsync(ct));
        }).WithTags("Console").RequireAuthorization();

        app.MapGet("/console/geo/config", async (HttpContext http, ConsoleGeoService service, CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            return Results.Ok(await service.ObterConfigAsync(ct));
        }).WithTags("Console").RequireAuthorization();

        app.MapPut("/console/geo/config", async (
            HttpContext http,
            ConsoleGeoService service,
            ConsoleGeoConfigSave pedido,
            CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            return Results.Ok(await service.SalvarConfigAsync(pedido, ct));
        }).WithTags("Console").RequireAuthorization();

        app.MapPost("/console/geo/coordenadas", async (
            HttpContext http,
            ConsoleGeoService service,
            List<ConsoleGeoCoordenada> itens,
            CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();

            var alterados = await service.SalvarCoordenadasAsync(itens, ct);
            return Results.Ok(new { alterados });
        }).WithTags("Console").RequireAuthorization();

        return app;
    }

    private static bool IsConsoleOperator(HttpContext http)
        => ConsoleAccess.IsAllowed(http.User.FindFirst("email")?.Value);

    private static IResult Forbidden()
        => Results.Json(new { title = "Acesso negado" }, statusCode: StatusCodes.Status403Forbidden);

    private static async Task<(Guid Id, string Nome)?> ResolveAdminAsync(
        ITenantContext tenant,
        IUserRepository users,
        CancellationToken ct)
    {
        if (tenant.UsuarioId is not Guid adminId)
            return null;

        var user = await users.GetByIdAsync(adminId, ct);
        if (user is null)
            return null;

        var nome = string.IsNullOrWhiteSpace(user.Name) ? user.Email : user.Name;
        return (adminId, nome);
    }

    private static DateTime? NormalizeFrom(DateTime? value)
    {
        if (!value.HasValue) return null;
        var d = value.Value;
        if (d.Kind == DateTimeKind.Unspecified)
            return DateTime.SpecifyKind(d.Date, DateTimeKind.Utc);
        return d.Kind == DateTimeKind.Local ? d.ToUniversalTime() : d;
    }

    private static DateTime? NormalizeTo(DateTime? value)
    {
        if (!value.HasValue) return null;
        var d = value.Value;
        if (d.Kind == DateTimeKind.Unspecified)
        {
            var end = d.Date.AddDays(1).AddTicks(-1);
            return DateTime.SpecifyKind(end, DateTimeKind.Utc);
        }
        return d.Kind == DateTimeKind.Local ? d.ToUniversalTime() : d;
    }
}
