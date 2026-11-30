using Conora.Domain.Ports;
using Conora.Repository.Interface;
using Conora.Services;

namespace Conora.Worker.Jobs;

/// <summary>From 08:00 America/Sao_Paulo, one push per user listing categories due that day.</summary>
public sealed class BillsDueTodayWorker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<BillsDueTodayWorker> _logger;

    public BillsDueTodayWorker(IServiceScopeFactory scopes, ILogger<BillsDueTodayWorker> logger)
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
                    _logger.LogInformation("Avisos de contas vencendo hoje: {Count}.", sent);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Falha no aviso de contas vencendo hoje.");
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
                if (await scope.ServiceProvider.GetRequiredService<BillsDueTodayService>()
                        .SendForCurrentUserAsync(ct))
                    sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Bills-due push failed for user {UserId}", id);
            }
        }

        return sent;
    }
}
