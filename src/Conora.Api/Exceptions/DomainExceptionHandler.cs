using Conora.Domain.Entities;
using Conora.Domain.Exceptions;
using Conora.Domain.Ports;
using Conora.Infrastructure.Persistence;
using Conora.Services;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Conora.Api.Exceptions;

public sealed class DomainExceptionHandler : IExceptionHandler
{
    private readonly ILogger<DomainExceptionHandler> _logger;
    private readonly IServiceScopeFactory _scopes;

    public DomainExceptionHandler(ILogger<DomainExceptionHandler> logger, IServiceScopeFactory scopes)
    {
        _logger = logger;
        _scopes = scopes;
    }

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException)
            return false;

        var (statusCode, title) = Map(exception);
        var recordedStatus = statusCode ?? StatusCodes.Status500InternalServerError;
        var recordedTitle = statusCode is null ? HealthFailure.Internal : title;
        await RecordAsync(httpContext, recordedStatus, recordedTitle, exception, cancellationToken);

        if (statusCode is null)
            return false;

        _logger.LogWarning(exception, "Requisição rejeitada com {StatusCode}: {Title}", statusCode, title);

        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = exception.Message,
            Type = $"https://httpstatuses.io/{statusCode}",
            Instance = httpContext.Request.Path
        };

        if (exception is ValidationException validationException)
        {
            problemDetails.Extensions["errors"] = validationException.Errors;
            var friendly = validationException.Errors
                .SelectMany(pair => pair.Value)
                .FirstOrDefault(message => !string.IsNullOrWhiteSpace(message));
            if (!string.IsNullOrWhiteSpace(friendly))
                problemDetails.Detail = friendly;
            if (!string.IsNullOrWhiteSpace(validationException.Code))
                problemDetails.Extensions["code"] = validationException.Code;
        }

        httpContext.Response.StatusCode = statusCode.Value;
        await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);
        return true;
    }

    private async Task RecordAsync(
        HttpContext httpContext, int statusCode, string title, Exception exception, CancellationToken ct)
    {
        if (httpContext.Request.Path.StartsWithSegments("/health"))
            return;
        if (httpContext.Items.ContainsKey("conora-failure-recorded"))
            return;

        httpContext.Items["conora-failure-recorded"] = true;
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.RequestFailures.Add(RequestFailure.Record(statusCode, title, Area(httpContext.Request.Path)));
            await db.SaveChangesAsync(ct);
            await NotifyOnboardingAsync(scope.ServiceProvider, httpContext, statusCode, title, exception, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug(ex, "Falha ao registrar erro operacional.");
        }
    }

    /// <summary>
    /// Runs only after the failure row is stored. Posts when that row is a 5xx
    /// during open onboarding. Validation, password and access stay in the log only.
    /// </summary>
    private async Task NotifyOnboardingAsync(
        IServiceProvider services,
        HttpContext httpContext,
        int statusCode,
        string title,
        Exception exception,
        CancellationToken ct)
    {
        if (!OnboardingAlert.ShouldPost(statusCode, title))
            return;

        if (!OnboardingPhases.TryLabel(PhaseId(httpContext), out var phase))
            return;

        var raw = httpContext.User.FindFirst("sub")?.Value
                  ?? httpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(raw, out var userId))
            return;

        try
        {
            var slack = services.GetRequiredService<ISlackNotifier>();
            if (!slack.IsConfigured)
                return;

            var db = services.GetRequiredService<AppDbContext>();
            var user = await db.Users.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == userId && u.DeletedAt == null, ct);
            if (user is null || user.OnboardingCompleted)
                return;

            var name = string.IsNullOrWhiteSpace(user.Name) ? user.Email : user.Name.Trim();
            var error = OnboardingPhases.NormalizeError(exception.Message);
            if (error.Length == 0)
                error = title;
            await slack.NotifyOnboardingIssueAsync(new SlackOnboardingNotice(name, phase, error), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Slack onboarding notice failed.");
        }
    }

    private static string? PhaseId(HttpContext httpContext)
    {
        if (httpContext.Request.Headers.TryGetValue("X-Conora-Onboarding-Phase", out var header)
            && OnboardingPhases.TryLabel(header.ToString(), out _))
            return header.ToString();

        var path = httpContext.Request.Path.Value ?? "";
        if (path.Contains("/onboarding/welcome-video", StringComparison.OrdinalIgnoreCase))
            return "video";
        if (path.Contains("/profile/jornada", StringComparison.OrdinalIgnoreCase))
            return "diagnosis";
        if (path.Contains("/onboarding/complete", StringComparison.OrdinalIgnoreCase))
            return "instructions";
        return null;
    }

    private static string Area(PathString path)
    {
        var value = path.Value;
        if (string.IsNullOrEmpty(value))
            return "raiz";

        var head = value.Trim('/');
        var slash = head.IndexOf('/');
        if (slash >= 0)
            head = head[..slash];
        if (head.Length == 0)
            return "raiz";
        return head.Length <= 40 ? head.ToLowerInvariant() : head[..40].ToLowerInvariant();
    }

    private static (int? StatusCode, string Title) Map(Exception exception) => exception switch
    {
        ValidationException => (StatusCodes.Status400BadRequest, HealthFailure.InvalidRequest),
        NotFoundException => (StatusCodes.Status404NotFound, "Recurso não encontrado"),
        MonthClosedException => (StatusCodes.Status409Conflict, "Mês fechado"),
        SystemCategoryProtectedException => (StatusCodes.Status409Conflict, "Conta padrão protegida"),
        PlanReadOnlyException => (StatusCodes.Status402PaymentRequired, "Modo somente leitura"),
        PlanBlockedException => (StatusCodes.Status402PaymentRequired, "Conta bloqueada"),
        ForbiddenException { Message: "Usuário não autenticado" } => (StatusCodes.Status401Unauthorized, HealthFailure.Unauthorized),
        ForbiddenException => (StatusCodes.Status403Forbidden, HealthFailure.Forbidden),
        UserNotFoundException => (StatusCodes.Status404NotFound, "Usuário não encontrado"),
        DuplicateEmailException => (StatusCodes.Status409Conflict, "Conta existente"),
        DuplicateCpfException => (StatusCodes.Status409Conflict, "CPF duplicado"),
        SocialAccountExistsException => (StatusCodes.Status409Conflict, "Conta já existe"),
        AccountNotFoundException => (StatusCodes.Status404NotFound, "Conta não encontrada"),
        InvalidCredentialsException => (StatusCodes.Status401Unauthorized, HealthFailure.Unauthorized),
        InvalidTokenException => (StatusCodes.Status401Unauthorized, HealthFailure.InvalidToken),
        UnauthorizedAccessException => (StatusCodes.Status401Unauthorized, HealthFailure.Unauthorized),
        GoogleAuthDisabledException => (StatusCodes.Status503ServiceUnavailable, "Google indisponível"),
        AppleAuthDisabledException => (StatusCodes.Status503ServiceUnavailable, "Apple indisponível"),
        DomainException => (StatusCodes.Status400BadRequest, HealthFailure.BusinessError),
        _ => (null, HealthFailure.Internal)
    };
}
