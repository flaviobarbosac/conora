using Conora.Domain.Entities;
using Conora.Domain.Enums;
using Conora.Domain.Services;
using Conora.Repository.Interface;
using Conora.Services.Contracts;
using Conora.Services.Engagement;
using Microsoft.Extensions.Logging;

namespace Conora.Services;

/// <summary>
/// Push when a category first reaches the user's budget-alert percent (default 70).
/// The tap opens the list of categories already in that band.
/// </summary>
public static class BudgetAttentionCopy
{
    public const string PushCode = "BUDGET_ATTENTION_PUSH";
    /// <summary>Cap blocked today; orchestrator retries once on a later local day.</summary>
    public const string PendingCode = "BUDGET_ATTENTION_PENDING";

    public static bool Counts(BudgetLineResponse line)
        => !line.IsGroup
           && line.CategoryId is not null
           && line.Percent is not null
           && line.Status is "Attention" or "Limit" or "Exceeded"
           && !(line.Section == CategorySection.Income && line.Status == "Exceeded");

    public static string Message(string categoryName)
        => $"{categoryName} já chegou no alerta que você definiu. Quer olhar?";

    public static string Route(string competenceYm)
        => "/atencao?competenceYm=" + Uri.EscapeDataString(competenceYm);
}

public sealed class BudgetAttentionNotifier
{
    private readonly IFinanceRepository _repo;
    private readonly IUnitOfWork _uow;
    private readonly EngagementDispatchService _gate;
    private readonly ILogger<BudgetAttentionNotifier> _logger;

    public BudgetAttentionNotifier(
        IFinanceRepository repo,
        IUnitOfWork uow,
        EngagementDispatchService gate,
        ILogger<BudgetAttentionNotifier> logger)
    {
        _repo = repo;
        _uow = uow;
        _gate = gate;
        _logger = logger;
    }

    /// <summary>Sends one push per category that is in the alert band and was not pushed this month.</summary>
    public async Task NotifyAsync(BudgetResponse budget, IEnumerable<Guid> categoryIds, CancellationToken ct)
    {
        try
        {
            var wanted = categoryIds.ToHashSet();
            if (wanted.Count == 0)
                return;

            foreach (var line in budget.Lines.Where(line => line.CategoryId is Guid id && wanted.Contains(id) && BudgetAttentionCopy.Counts(line)))
            {
                var categoryId = line.CategoryId!.Value;
                await TrySendLineAsync(budget, line, categoryId, fromRetry: false, ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Budget attention push failed for {CompetenceYm}", budget.CompetenceYm);
        }
    }

    /// <summary>One next-day attempt for categories still pending from a full daily cap.</summary>
    public async Task<bool> RetryPendingAsync(BudgetResponse budget, string? timeZoneId, DateTime utcNow, CancellationToken ct)
    {
        var pending = await _repo.ListAsync<AlertSeen>(
            s => s.CompetenceYm == budget.CompetenceYm && s.Code == BudgetAttentionCopy.PendingCode,
            ct,
            track: true);
        if (pending.Count == 0)
            return false;

        var today = UserTimeZone.LocalDateKey(utcNow, timeZoneId);
        var sentAny = false;
        foreach (var row in pending)
        {
            if (row.CategoryId is not Guid categoryId)
                continue;
            if (string.CompareOrdinal(UserTimeZone.LocalDateKey(row.SeenAt, timeZoneId), today) >= 0)
                continue;

            var line = budget.Lines.FirstOrDefault(l => l.CategoryId == categoryId);
            if (line is null || !BudgetAttentionCopy.Counts(line))
            {
                _repo.SoftDelete(row);
                continue;
            }

            var sent = await TrySendLineAsync(budget, line, categoryId, fromRetry: true, ct);
            if (sent)
                sentAny = true;
            else
            {
                // One next-day attempt only — stop retrying even if the gate still refuses.
                _repo.SoftDelete(row);
                _repo.Add(AlertSeen.Mark(budget.CompetenceYm, BudgetAttentionCopy.PushCode, categoryId, utcNow));
            }
        }

        await _uow.SaveChangesAsync(ct);
        return sentAny;
    }

    private async Task<bool> TrySendLineAsync(
        BudgetResponse budget,
        BudgetLineResponse line,
        Guid categoryId,
        bool fromRetry,
        CancellationToken ct)
    {
        var already = await _repo.AnyAsync<AlertSeen>(
            s => s.CompetenceYm == budget.CompetenceYm
                 && s.Code == BudgetAttentionCopy.PushCode
                 && s.CategoryId == categoryId,
            ct);
        if (already)
            return false;

        var sent = await _gate.TrySendAsync(
            new EngagementSendRequest(
                EngagementKind.BudgetAttention,
                "Conora",
                BudgetAttentionCopy.Message(line.CategoryName),
                $"budget_att_{categoryId:N}",
                new Dictionary<string, string>
                {
                    ["route"] = BudgetAttentionCopy.Route(budget.CompetenceYm),
                    ["competenceYm"] = budget.CompetenceYm,
                    ["categoryId"] = categoryId.ToString(),
                    ["code"] = "BUDGET_ATTENTION"
                },
                AllowWhenOpenedToday: true),
            ct);

        if (sent)
        {
            var pendings = await _repo.ListAsync<AlertSeen>(
                s => s.CompetenceYm == budget.CompetenceYm
                     && s.Code == BudgetAttentionCopy.PendingCode
                     && s.CategoryId == categoryId,
                ct,
                track: true);
            foreach (var p in pendings)
                _repo.SoftDelete(p);

            _repo.Add(AlertSeen.Mark(budget.CompetenceYm, BudgetAttentionCopy.PushCode, categoryId, DateTime.UtcNow));
            await _uow.SaveChangesAsync(ct);
            return true;
        }

        if (!fromRetry)
        {
            var hasPending = await _repo.AnyAsync<AlertSeen>(
                s => s.CompetenceYm == budget.CompetenceYm
                     && s.Code == BudgetAttentionCopy.PendingCode
                     && s.CategoryId == categoryId,
                ct);
            if (!hasPending)
            {
                _repo.Add(AlertSeen.Mark(budget.CompetenceYm, BudgetAttentionCopy.PendingCode, categoryId, DateTime.UtcNow));
                await _uow.SaveChangesAsync(ct);
            }
        }

        return false;
    }
}
