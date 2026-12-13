using Conora.Services;

namespace Conora.Worker.Jobs;

public sealed class WhatsAppInboundWindowPurgeWorker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<WhatsAppInboundWindowPurgeWorker> _logger;

    public WhatsAppInboundWindowPurgeWorker(
        IServiceScopeFactory scopes,
        ILogger<WhatsAppInboundWindowPurgeWorker> logger)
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
                var purged = await scope.ServiceProvider.GetRequiredService<WhatsAppInboundWindowService>()
                    .PurgeExpiredAsync(stoppingToken);
                if (purged > 0)
                    _logger.LogInformation("Expurgadas {Count} janelas de WhatsApp expiradas.", purged);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Falha no expurgo das janelas de WhatsApp.");
            }

            await Task.Delay(Interval, stoppingToken);
        }
    }
}
