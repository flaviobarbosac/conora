using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Conora.Services;

/// <summary>
/// Polls the live-broadcast queue. Manual sends and this poller both call
/// <see cref="WhatsAppLiveBroadcastService.SendToAccountPhoneAsync"/>.
/// </summary>
public sealed class WhatsAppLiveBroadcastWorker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<WhatsAppLiveBroadcastWorker> _logger;

    public WhatsAppLiveBroadcastWorker(IServiceScopeFactory scopes, ILogger<WhatsAppLiveBroadcastWorker> logger)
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
                var count = await scope.ServiceProvider.GetRequiredService<WhatsAppLiveBroadcastService>()
                    .ProcessDueAsync(stoppingToken);
                if (count > 0)
                    _logger.LogInformation("Disparos WhatsApp processados: {Count}.", count);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Falha no agendador de WhatsApp live.");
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
