using Conora.Domain.Catalog;
using Conora.Services;
using Conora.Services.Contracts;
using Conora.Services.Engagement;

namespace Conora.Api.Endpoints;

public static class PushEndpoints
{
    public static IEndpointRouteBuilder MapPushEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/push").WithTags("Push").RequireAuthorization();

        group.MapGet("/tokens", async (PushNotificationService service, CancellationToken ct) =>
            Results.Ok(await service.ListMineAsync(ct)));

        group.MapPost("/tokens", async (RegisterPushTokenRequest request, PushNotificationService service, CancellationToken ct) =>
            Results.Ok(await service.RegisterAsync(request, ct)));

        group.MapPost("/tokens/unregister", async (UnregisterPushTokenRequest request, PushNotificationService service, CancellationToken ct) =>
        {
            await service.UnregisterAsync(request, ct);
            return Results.NoContent();
        });

        group.MapPost("/opened", async (TouchOpenedRequest request, EngagementUserService service, CancellationToken ct) =>
        {
            await service.TouchOpenedAsync(request, ct);
            return Results.NoContent();
        });

        group.MapPost("/permission-explained", async (EngagementUserService service, CancellationToken ct) =>
        {
            await service.MarkPermissionExplainedAsync(ct);
            return Results.NoContent();
        });

        group.MapPost("/day-zero", async (EngagementUserService service, CancellationToken ct) =>
        {
            await service.MarkDayZeroAsync(ct);
            return Results.NoContent();
        });

        group.MapPost("/snooze-daily", async (EngagementUserService service, CancellationToken ct) =>
        {
            await service.SnoozeDailyReminderAsync(ct);
            return Results.NoContent();
        });

        group.MapPost("/restart-from-zero", async (EngagementUserService service, CancellationToken ct) =>
        {
            await service.RestartFromZeroAsync(ct);
            return Results.NoContent();
        });

        group.MapPost("/prior-tracking", async (PriorTrackingRequest request, EngagementUserService service, CancellationToken ct) =>
        {
            await service.SetPriorTrackingAsync(request, ct);
            return Results.NoContent();
        });

        // Smoke test: push to the caller's registered devices.
        group.MapPost("/test", async (SendPushRequest? request, PushNotificationService service, CancellationToken ct) =>
        {
            var body = request ?? new SendPushRequest("Conora", "Teste de push notification");
            if (string.IsNullOrWhiteSpace(body.Title))
                body = body with { Title = "Conora" };
            if (string.IsNullOrWhiteSpace(body.Body))
                body = body with { Body = "Teste de push notification" };
            return Results.Ok(await service.SendTestAsync(body, ct));
        });

        // Sending to other accounts is reserved for console operators; anyone else only reaches their own devices.
        group.MapPost("/send", async (SendPushRequest request, HttpContext http, PushNotificationService service, CancellationToken ct) =>
        {
            if (request.UserIds is { Count: > 0 } && !ConsoleAccess.IsAllowed(http.User.FindFirst("email")?.Value))
                return Results.Json(new { title = "Acesso negado" }, statusCode: StatusCodes.Status403Forbidden);

            return Results.Ok(await service.SendAsync(request, ct));
        });

        group.MapGet("/status", (PushNotificationService service) =>
            Results.Ok(new { configured = service.IsConfigured }));

        return app;
    }
}
