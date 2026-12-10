using Conora.Domain.Entities;
using Conora.Domain.Enums;
using Conora.Domain.Services;

namespace Conora.Services;

public sealed partial class BudgetService
{
    /// <summary>
    /// Opening stays zero. Months already on record keep their result as the anchor.
    /// A later change, or a balance registered after that, moves only the difference into every following month.
    /// </summary>
    private async Task<(decimal Effect, decimal Balance)> ResolveSequenceAsync(
        string ym,
        decimal ownResult,
        SharingScope scope,
        CancellationToken ct)
    {
        var anchors = await _repo.ListAsync<MonthResultAnchor>(a => a.Scope == scope, ct);
        if (anchors.Count == 0)
        {
            await SeedAnchorsAsync(ym, ownResult, scope, ct);
            return (0m, MonthSequence.Balance(ownResult, 0m));
        }

        var prior = new HashSet<string>(StringComparer.Ordinal);
        foreach (var anchor in anchors)
        {
            if (string.CompareOrdinal(anchor.CompetenceYm, ym) < 0)
                prior.Add(anchor.CompetenceYm);
        }

        foreach (var month in await ListActivityMonthsAsync(scope, ct))
        {
            if (string.CompareOrdinal(month, ym) < 0)
                prior.Add(month);
        }

        var own = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var month in prior)
            own[month] = await OwnResultAsync(month, scope, ct);

        var anchorMap = anchors.ToDictionary(a => a.CompetenceYm, a => a.Amount, StringComparer.Ordinal);
        foreach (var (month, amount) in own)
        {
            if (string.CompareOrdinal(month, "2026-09") < 0 && !anchorMap.ContainsKey(month))
                anchorMap[month] = amount;
        }

        var effect = MonthSequence.EffectBefore(ym, own, anchorMap);
        return (effect, MonthSequence.Balance(ownResult, effect));
    }

    private async Task SeedAnchorsAsync(
        string ym,
        decimal ownResult,
        SharingScope scope,
        CancellationToken ct)
    {
        var months = await ListActivityMonthsAsync(scope, ct);
        months.Add(ym);
        var wrote = false;
        foreach (var month in months)
        {
            var amount = month == ym ? ownResult : await OwnResultAsync(month, scope, ct);
            if (amount == 0m)
                continue;

            _repo.Add(MonthResultAnchor.Create(month, scope, amount));
            wrote = true;
        }

        if (!wrote)
            _repo.Add(MonthResultAnchor.Create(ym, scope, ownResult));

        await _uow.SaveChangesAsync(ct);
    }

    private async Task<HashSet<string>> ListActivityMonthsAsync(SharingScope scope, CancellationToken ct)
    {
        var userIds = await _family.GetReadableUsuarioIdsAsync(ct, scope);
        var entryMonths = await _repo.QueryForUsuariosAsync<Entry, string>(
            userIds, q => q.Select(e => e.CompetenceYm).Distinct(), ct);
        var purchaseMonths = await _repo.QueryForUsuariosAsync<CardPurchase, string>(
            userIds, q => q.Select(p => p.CompetenceYm).Distinct(), ct);
        return entryMonths.Concat(purchaseMonths).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Opening balance of a competence is the closing balance of the previous month,
    /// only when that previous month is closed (chained across consecutive closed months).
    /// Calculated per sharing scope (Family or Personal) so views never mix.
    /// </summary>
    public async Task<decimal> GetOpeningBalanceAsync(
        string competenceYm,
        SharingScope? sharingScope,
        CancellationToken ct)
    {
        var ym = Competence.Require(competenceYm);
        var scope = await _family.ResolveSharingScopeAsync(sharingScope, ct);
        var closedMonths = await ListClosedMonthsAsync(scope, ct);
        if (closedMonths.Count == 0)
            return 0m;

        var chain = new List<string>();
        var cursor = Competence.AddMonths(ym, -1);
        for (var i = 0; i < 120 && closedMonths.Contains(cursor); i++)
        {
            chain.Add(cursor);
            cursor = Competence.AddMonths(cursor, -1);
        }

        if (chain.Count == 0)
            return 0m;

        decimal total = 0m;
        foreach (var month in chain)
            total += await OwnResultAsync(month, scope, ct);

        return total;
    }

    private async Task<HashSet<string>> ListClosedMonthsAsync(SharingScope scope, CancellationToken ct)
    {
        var selfId = _family.RequireUserId();
        var lockUserId = scope == SharingScope.Family
            ? await _family.GetBudgetOwnerUsuarioIdAsync(ct) ?? selfId
            : selfId;
        var locks = await _repo.ListForUsuariosAsync<MonthLock>(
            [lockUserId], m => m.IsClosed, ct);
        return locks.Select(m => m.CompetenceYm).ToHashSet(StringComparer.Ordinal);
    }

    private async Task<decimal> OwnResultAsync(string ym, SharingScope scope, CancellationToken ct)
    {
        var userIds = await _family.GetReadableUsuarioIdsAsync(ct, scope);
        var multi = userIds.Count > 1;
        var actuals = await GetActualsAsync(ym, ct, scope);
        var accounts = (await _categories.ListAsync(null, true, false, ct)).ToDictionary(c => c.Id);
        if (multi)
            actuals = await RemapActualsAsync(actuals, accounts, userIds, ct);

        decimal Section(CategorySection section)
        {
            decimal sum = 0;
            foreach (var (id, amount) in actuals)
            {
                var resolved = accounts.TryGetValue(id, out var account) ? account.Section : CategorySection.Social;
                if (resolved == section)
                    sum += amount;
            }

            return sum;
        }

        var received = await GetReceivedIncomeAsync(ym, userIds, multi, scope, ct);
        return MonthBalance.FromReceived(
            received,
            Section(CategorySection.Discount),
            Section(CategorySection.Debt),
            Section(CategorySection.LifeProject),
            Section(CategorySection.Essential),
            Section(CategorySection.Social));
    }
}
