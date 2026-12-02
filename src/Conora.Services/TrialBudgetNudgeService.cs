using Conora.Domain.Entities;
using Conora.Domain.Enums;
using Conora.Domain.Ports;
using Conora.Domain.Services;
using Conora.Infrastructure.Billing;
using Conora.Infrastructure.Persistence;
using Conora.Services.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Conora.Services;

/// <summary>
/// E-mail + push on tasting day 1 and day 3 when the person still has no budget lines.
/// WhatsApp is not used (proactive alerts go push/e-mail only).
/// </summary>
public sealed class TrialBudgetNudgeService
{
    private readonly AppDbContext _db;
    private readonly IEmailSender _email;
    private readonly PushNotificationService _push;
    private readonly IConfiguration _config;
    private readonly ILogger<TrialBudgetNudgeService> _logger;
    private readonly long _hotmartProductId;

    public TrialBudgetNudgeService(
        AppDbContext db,
        IEmailSender email,
        PushNotificationService push,
        IConfiguration config,
        ILogger<TrialBudgetNudgeService> logger,
        IOptions<HotmartOptions> hotmart)
    {
        _db = db;
        _email = email;
        _push = push;
        _config = config;
        _logger = logger;
        _hotmartProductId = hotmart.Value.ProductId;
    }

    public async Task<int> SendDueAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var users = await _db.Users.IgnoreQueryFilters()
            .Where(user => user.DeletedAt == null
                && (user.BudgetNudgeDay1SentAtUtc == null || user.BudgetNudgeDay3SentAtUtc == null))
            .ToListAsync(ct);
        if (users.Count == 0)
            return 0;

        var subscriptions = await _db.WorkspaceSubscriptions.IgnoreQueryFilters().AsNoTracking()
            .Where(sub => sub.DeletedAt == null)
            .ToListAsync(ct);
        var own = subscriptions
            .GroupBy(sub => sub.UsuarioId)
            .ToDictionary(
                group => group.Key,
                group => group.FirstOrDefault(sub => sub.IsWritable(now)) ?? group.OrderByDescending(sub => sub.ExpiresAt).First());

        var withBudget = await _db.BudgetLines.IgnoreQueryFilters().AsNoTracking()
            .Where(line => line.DeletedAt == null)
            .Select(line => line.UsuarioId)
            .Distinct()
            .ToListAsync(ct);
        var budgetOwners = withBudget.ToHashSet();

        var courseEnds = await CourseEndsAsync(now, ct);
        var link = $"{PublicWebBase()}/app/orcamento";
        var sent = 0;

        foreach (var user in users)
        {
            if (budgetOwners.Contains(user.Id))
            {
                // Already has a budget: mark both so we never nudge again.
                if (user.BudgetNudgeDay1SentAtUtc is null)
                    user.MarkBudgetNudgeDay1(now);
                if (user.BudgetNudgeDay3SentAtUtc is null)
                    user.MarkBudgetNudgeDay3(now);
                continue;
            }

            own.TryGetValue(user.Id, out var subscription);
            courseEnds.TryGetValue(user.Email.Trim(), out var courseEnd);
            var isStudent = courseEnd is not null || user.IsTrainingStudent;
            var trialOverride = user.TrialEndsAtUtc ?? (isStudent ? courseEnd : null);
            var state = AccessPolicy.Evaluate(
                user.CreatedAt,
                subscription,
                now,
                isStudent,
                trialOverride,
                user.ComplimentaryAccessIndefinite,
                user.ComplimentaryAccessUntilUtc);

            if (state.Phase is not (AccessPhase.Trial or AccessPhase.Grace))
                continue;

            if (TrialBudgetNudgePace.IsDay1Due(user.CreatedAt, user.BudgetNudgeDay1SentAtUtc, now))
            {
                if (await TrySendAsync(user, day: 1, link, now, ct))
                    sent++;
            }

            if (TrialBudgetNudgePace.IsDay3Due(user.CreatedAt, user.BudgetNudgeDay3SentAtUtc, now))
            {
                if (await TrySendAsync(user, day: 3, link, now, ct))
                    sent++;
            }
        }

        await _db.SaveChangesAsync(ct);
        return sent;
    }

    private async Task<bool> TrySendAsync(User user, int day, string link, DateTime now, CancellationToken ct)
    {
        try
        {
            var notice = day == 1
                ? ConoraEmailCatalog.BudgetNudgeDay1(user.Name, link)
                : ConoraEmailCatalog.BudgetNudgeDay3(user.Name, link);

            if (user.EmailsEnabled)
                await _email.SendAsync(user.Email, notice.Subject, notice.Content, ct);

            await TryPushAsync(user.Id, day, ct);

            if (day == 1)
                user.MarkBudgetNudgeDay1(now);
            else
                user.MarkBudgetNudgeDay3(now);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Budget nudge day {Day} failed for {Email}.", day, user.Email);
            return false;
        }
    }

    private async Task TryPushAsync(Guid userId, int day, CancellationToken ct)
    {
        try
        {
            var title = day == 1 ? "Monte o orçamento" : "Orçamento ainda em branco";
            var body = day == 1
                ? "Coloque o previsto do mês. É o passo que organiza o resto."
                : "Ainda dá tempo de montar o orçamento nesta degustação.";
            await _push.SendAsync(
                new SendPushRequest(
                    title,
                    body,
                    new Dictionary<string, string>
                    {
                        ["type"] = day == 1 ? "budget_nudge_day1" : "budget_nudge_day3",
                        ["route"] = "/orcamento"
                    },
                    [userId]),
                ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Budget nudge push day {Day} failed for {UserId}.", day, userId);
        }
    }

    private async Task<Dictionary<string, DateTime?>> CourseEndsAsync(DateTime now, CancellationToken ct)
    {
        var map = new Dictionary<string, DateTime?>(StringComparer.OrdinalIgnoreCase);
        if (_hotmartProductId <= 0)
            return map;

        var rows = await _db.HotmartCoursePurchases.AsNoTracking()
            .Where(purchase => purchase.ProductId == _hotmartProductId)
            .ToListAsync(ct);
        foreach (var group in rows.GroupBy(purchase => purchase.Email.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            var unlock = group
                .Where(purchase => !purchase.IsRevoked)
                .Select(purchase => HotmartCoursePurchase.AccessAvailableAtUtc(purchase.AcquiredAt))
                .Where(at => at <= now)
                .OrderByDescending(at => at)
                .FirstOrDefault();
            map[group.Key] = unlock == default ? null : unlock.AddDays(AccessPolicy.StudentTrialDays);
        }

        return map;
    }

    private string PublicWebBase()
    {
        var configured = _config["App:PublicWebUrl"];
        if (!string.IsNullOrWhiteSpace(configured))
            return configured.TrimEnd('/');
        var cors = _config["Cors:Origins:0"];
        if (!string.IsNullOrWhiteSpace(cors))
            return cors.TrimEnd('/');
        return "https://conora.com.br";
    }
}
