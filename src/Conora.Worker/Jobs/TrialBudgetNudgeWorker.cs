using Conora.Services;

namespace Conora.Worker.Jobs;

/// <summary>Day-1 and day-3 tasting nudges to build the month budget.</summary>
public sealed class TrialBudgetNudgeWorker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<TrialBudgetNudgeWorker> _logger;

    public TrialBudgetNudgeWorker(IServiceScopeFactory scopes, ILogger<TrialBudgetNudgeWorker> logger)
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
                await using var scope = _scopes.CreateAsyncScope();
                var sent = await scope.ServiceProvider.GetRequiredService<TrialBudgetNudgeService>()
                    .SendDueAsync(stoppingToken);
                if (sent > 0)
                    _logger.LogInformation("Avisos de orçamento (D1/D3) enviados: {Count}.", sent);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Falha no aviso de orçamento D1/D3.");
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
}
