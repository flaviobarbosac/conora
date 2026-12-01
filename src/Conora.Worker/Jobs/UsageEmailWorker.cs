using Conora.Services;

namespace Conora.Worker.Jobs;

/// <summary>Sends the usage lessons: one per day for new people, and the full series for people already in.</summary>
public sealed class UsageEmailWorker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(10);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<UsageEmailWorker> _logger;

    public UsageEmailWorker(IServiceScopeFactory scopes, ILogger<UsageEmailWorker> logger)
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
                var sent = await scope.ServiceProvider.GetRequiredService<UsageEmailService>()
                    .SendDueAsync(stoppingToken);
                if (sent > 0)
                    _logger.LogInformation("E-mails de uso enviados: {Count}.", sent);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Falha nos e-mails de uso.");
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
