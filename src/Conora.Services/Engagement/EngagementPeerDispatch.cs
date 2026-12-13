using Conora.Domain.Enums;
using Conora.Domain.Ports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Conora.Services.Engagement;

/// <summary>
/// Sends an engagement push as another user (fresh DI scope + tenant), so the gate
/// applies their window, caps and "already opened" rules.
/// </summary>
public sealed class EngagementPeerDispatch
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<EngagementPeerDispatch> _logger;

    public EngagementPeerDispatch(IServiceScopeFactory scopes, ILogger<EngagementPeerDispatch> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    public async Task<bool> TrySendAsAsync(Guid usuarioId, EngagementSendRequest request, CancellationToken ct)
    {
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(usuarioId);
            return await scope.ServiceProvider
                .GetRequiredService<EngagementDispatchService>()
                .TrySendAsync(request, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Peer engagement failed for {UserId} kind {Kind}", usuarioId, request.Kind);
            return false;
        }
    }
}
