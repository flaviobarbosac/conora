using System.Security.Claims;
using Conora.Domain.Catalog;
using Conora.Domain.Ports;
using Conora.Services;
using Conora.Services.Contracts;

namespace Conora.Api.Endpoints;

public static class LiveEndpoints
{
    public static IEndpointRouteBuilder MapLiveEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/console/lives", async (HttpContext http, LiveSessionService service, CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();
            return Results.Ok(await service.ListAsync(ct));
        }).WithTags("Console").RequireAuthorization();

        app.MapGet("/console/lives/{id:guid}", async (
            Guid id,
            HttpContext http,
            LiveSessionService service,
            CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();
            var detail = await service.GetAsync(id, ct);
            return detail is null ? Results.NotFound() : Results.Ok(detail);
        }).WithTags("Console").RequireAuthorization();

        app.MapPost("/console/lives", async (
            HttpContext http,
            LiveSessionUpsertRequest request,
            LiveSessionService service,
            CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();
            return Results.Ok(await service.CreateAsync(request, ct));
        }).WithTags("Console").RequireAuthorization();

        app.MapPut("/console/lives/{id:guid}", async (
            Guid id,
            HttpContext http,
            LiveSessionUpsertRequest request,
            LiveSessionService service,
            CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();
            var detail = await service.UpdateAsync(id, request, ct);
            return detail is null ? Results.NotFound() : Results.Ok(detail);
        }).WithTags("Console").RequireAuthorization();

        app.MapPost("/console/lives/{id:guid}/cancel", async (
            Guid id,
            HttpContext http,
            LiveSessionService service,
            CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();
            var detail = await service.CancelAsync(id, ct);
            return detail is null ? Results.NotFound() : Results.Ok(detail);
        }).WithTags("Console").RequireAuthorization();

        app.MapDelete("/console/lives/{id:guid}", async (
            Guid id,
            HttpContext http,
            LiveSessionService service,
            CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();
            return await service.DeleteAsync(id, ct) ? Results.NoContent() : Results.NotFound();
        }).WithTags("Console").RequireAuthorization();

        app.MapDelete("/console/lives/{id:guid}/leads/{leadId:guid}", async (
            Guid id,
            Guid leadId,
            HttpContext http,
            LiveSessionService service,
            CancellationToken ct) =>
        {
            if (!IsConsoleOperator(http))
                return Forbidden();
            return await service.RemoveLeadAsync(id, leadId, ct) ? Results.NoContent() : Results.NotFound();
        }).WithTags("Console").RequireAuthorization();

        var pub = app.MapGroup("/public/lives").AllowAnonymous().WithTags("LivePublic");

        pub.MapGet("/{slug}", async (
            string slug,
            ITenantContext tenant,
            LiveSessionService service,
            CancellationToken ct) =>
        {
            var page = await service.GetPublicAsync(slug, tenant.UsuarioId, ct);
            return page is null ? Results.NotFound() : Results.Ok(page);
        });

        pub.MapPost("/{slug}/click", async (
            string slug,
            LiveClickRequest? request,
            ITenantContext tenant,
            LiveSessionService service,
            CancellationToken ct) =>
        {
            var recorded = await service.RecordClickAsync(
                slug,
                request ?? new LiveClickRequest(null),
                tenant.UsuarioId,
                ct);
            return recorded is null
                ? Results.NotFound()
                : Results.Ok(new { recorded = recorded.Value });
        });

        pub.MapPost("/{slug}/confirm", async (
            string slug,
            LiveConfirmRequest request,
            ITenantContext tenant,
            LiveSessionService service,
            CancellationToken ct) =>
        {
            var result = await service.ConfirmAsync(slug, request, tenant.UsuarioId, ct);
            return result is null ? Results.NotFound() : Results.Ok(result);
        });

        return app;
    }

    private static bool IsConsoleOperator(HttpContext http)
        => ConsoleAccess.IsAllowed(http.User.FindFirst("email")?.Value
            ?? http.User.FindFirst(ClaimTypes.Email)?.Value);

    private static IResult Forbidden()
        => Results.Json(new { title = "Acesso negado" }, statusCode: StatusCodes.Status403Forbidden);
}
