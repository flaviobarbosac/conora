using Conora.Domain.Ports;
using Conora.Repository.Interface;
using Conora.Services.Engagement;

namespace Conora.Worker.Jobs;

/// <summary>Every 15 minutes, evaluates engagement pushes for each active user.</summary>
public sealed class EngagementWorker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<EngagementWorker> _logger;

    public EngagementWorker(IServiceScopeFactory scopes, ILogger<EngagementWorker> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var sent = await RunOnceAsync(stoppingToken);
                if (sent > 0)
                    _logger.LogInformation("Engajamento: {Count} push(es).", sent);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Falha no worker de engajamento.");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task<int> RunOnceAsync(CancellationToken ct)
    {
        await using var listScope = _scopes.CreateAsyncScope();
        var ids = await listScope.ServiceProvider.GetRequiredService<IUserRepository>()
            .ListActiveUserIdsAsync(ct);

        var sent = 0;
        foreach (var id in ids)
        {
            try
            {
                await using var scope = _scopes.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(id);
                if (await scope.ServiceProvider.GetRequiredService<EngagementOrchestrator>()
                        .RunForCurrentUserAsync(ct))
                    sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Engajamento falhou para {UserId}", id);
            }
        }

        return sent;
    }
}
