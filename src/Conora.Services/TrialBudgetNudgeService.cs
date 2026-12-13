using Conora.Domain.Ports;
using Conora.Infrastructure.Billing;
using Conora.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Conora.Services;

/// <summary>
/// Former day-1 / day-3 budget nudge. Replaced by the D0–D30 journey (push + e-mail when refused).
/// Kept registered so older workers/tests that inject it still resolve.
/// </summary>
public sealed class TrialBudgetNudgeService
{
    public TrialBudgetNudgeService(
        AppDbContext db,
        IEmailSender email,
        PushNotificationService push,
        IConfiguration config,
        ILogger<TrialBudgetNudgeService> logger,
        IOptions<HotmartOptions> hotmart)
    {
    }

    public Task<int> SendDueAsync(CancellationToken ct) => Task.FromResult(0);
}
