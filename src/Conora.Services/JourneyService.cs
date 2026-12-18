using Conora.Domain.Exceptions;
using Conora.Domain.Ports;
using Conora.Repository.Interface;
using Conora.Services.Common;
using Conora.Services.Contracts;
using Microsoft.Extensions.Logging;

namespace Conora.Services;

/// <summary>Records free-tier navigation breadcrumbs for the abandonment console.</summary>
public sealed class JourneyService
{
    private readonly IAuditEventRepository _audits;
    private readonly IUnitOfWork _uow;
    private readonly ICorrelationContext _correlation;
    private readonly ITenantContext _tenant;
    private readonly IUserRepository? _users;
    private readonly ISlackNotifier? _slack;
    private readonly ILogger<JourneyService>? _logger;

    public JourneyService(
        IAuditEventRepository audits,
        IUnitOfWork uow,
        ICorrelationContext correlation,
        ITenantContext tenant,
        IUserRepository? users = null,
        ISlackNotifier? slack = null,
        ILogger<JourneyService>? logger = null)
    {
        _audits = audits;
        _uow = uow;
        _correlation = correlation;
        _tenant = tenant;
        _users = users;
        _slack = slack;
        _logger = logger;
    }

    public async Task TrackAsync(JourneyTrackRequest request, CancellationToken ct)
    {
        var userId = _tenant.UsuarioId ?? throw new ForbiddenException("Usuário não autenticado.");
        var path = (request.Path ?? "/").Trim();
        if (path.Length > 200)
            path = path[..200];
        var kind = string.IsNullOrWhiteSpace(request.Kind) ? "Navigate" : request.Kind.Trim();
        if (kind.Length > 40)
            kind = kind[..40];

        AuditRecorder.Record(_audits, _correlation, "Journey", userId, kind, new { path });
        await _uow.SaveChangesAsync(ct);
        await NotifyVideoStallAsync(userId, kind, ct);
    }

    /// <summary>After the journey row is stored. Stuck onboarding video only, and only while onboarding is open.</summary>
    private async Task NotifyVideoStallAsync(Guid userId, string kind, CancellationToken ct)
    {
        if (_slack is null || _users is null || !_slack.IsConfigured)
            return;
        if (!OnboardingAlert.TryVideoStall(kind, out var phase, out var error))
            return;

        try
        {
            var user = await _users.FindActiveByIdAsync(userId, ct);
            if (user is null || user.OnboardingCompleted)
                return;

            var name = string.IsNullOrWhiteSpace(user.Name) ? user.Email : user.Name.Trim();
            await _slack.NotifyOnboardingIssueAsync(new SlackOnboardingNotice(name, phase, error), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger?.LogWarning(ex, "Slack onboarding notice failed.");
        }
    }
}
