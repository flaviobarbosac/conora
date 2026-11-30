using System.Globalization;
using Conora.Domain.Entities;
using Conora.Domain.Enums;
using Conora.Repository.Interface;
using Conora.Services.Contracts;
using Microsoft.Extensions.Logging;

namespace Conora.Services;

/// <summary>
/// Push when a category first reaches the user's budget-alert percent (default 70).
/// The tap opens the list of categories already in that band.
/// </summary>
public static class BudgetAttentionCopy
{
    public const string PushCode = "BUDGET_ATTENTION_PUSH";

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static bool Counts(BudgetLineResponse line)
        => !line.IsGroup
           && line.CategoryId is not null
           && line.Percent is not null
           && line.Status is "Attention" or "Limit" or "Exceeded"
           && !(line.Section == CategorySection.Income && line.Status == "Exceeded");

    public static string Message(string categoryName, decimal percent)
        => $"conta {categoryName}: {percent.ToString("0.#", PtBr)}% usado. Atenção.";

    public static string Route(string competenceYm)
        => "/atencao?competenceYm=" + Uri.EscapeDataString(competenceYm);
}

public sealed class BudgetAttentionNotifier
{
    private readonly IFinanceRepository _repo;
    private readonly IUnitOfWork _uow;
    private readonly PushNotificationService _push;
    private readonly ILogger<BudgetAttentionNotifier> _logger;

    public BudgetAttentionNotifier(
        IFinanceRepository repo,
        IUnitOfWork uow,
        PushNotificationService push,
        ILogger<BudgetAttentionNotifier> logger)
    {
        _repo = repo;
        _uow = uow;
        _push = push;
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
                var already = await _repo.AnyAsync<AlertSeen>(
                    s => s.CompetenceYm == budget.CompetenceYm
                         && s.Code == BudgetAttentionCopy.PushCode
                         && s.CategoryId == categoryId,
                    ct);
                if (already)
                    continue;

                _repo.Add(AlertSeen.Mark(budget.CompetenceYm, BudgetAttentionCopy.PushCode, categoryId, DateTime.UtcNow));
                await _uow.SaveChangesAsync(ct);

                await _push.SendAsync(
                    new SendPushRequest(
                        "Conora",
                        BudgetAttentionCopy.Message(line.CategoryName, line.Percent!.Value),
                        new Dictionary<string, string>
                        {
                            ["type"] = "budget_attention",
                            ["route"] = BudgetAttentionCopy.Route(budget.CompetenceYm),
                            ["competenceYm"] = budget.CompetenceYm,
                            ["categoryId"] = categoryId.ToString(),
                            ["code"] = "BUDGET_ATTENTION"
                        }),
                    ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Budget attention push failed for {CompetenceYm}", budget.CompetenceYm);
        }
    }
}
