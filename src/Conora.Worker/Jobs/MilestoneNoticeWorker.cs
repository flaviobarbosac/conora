using Conora.Services;

namespace Conora.Worker.Jobs;

/// <summary>Push + e-mail celebrating newly granted milestones (08:00–20:59 in Brazil).</summary>
public sealed class MilestoneNoticeWorker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<MilestoneNoticeWorker> _logger;

    public MilestoneNoticeWorker(IServiceScopeFactory scopes, ILogger<MilestoneNoticeWorker> logger)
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
                var told = await scope.ServiceProvider.GetRequiredService<MilestoneNoticeService>()
                    .SendDueAsync(stoppingToken);
                if (told > 0)
                    _logger.LogInformation("Avisos de marco enviados: {Count}.", told);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Falha no aviso de marcos.");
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
