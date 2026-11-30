using System.Globalization;
using Conora.Domain.Entities;
using Conora.Domain.Ports;
using Conora.Repository.Interface;
using Conora.Services.Contracts;
using Microsoft.Extensions.Logging;

namespace Conora.Services;

/// <summary>
/// Once per calendar day, from 08:00 America/Sao_Paulo, one push with the categories due today.
/// No categories due means no push and no mark, so a day added later the same day still goes out once.
/// </summary>
public sealed class BillsDueTodayService
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private readonly IFinanceRepository _repo;
    private readonly IUnitOfWork _uow;
    private readonly ITenantContext _tenant;
    private readonly PushNotificationService _push;
    private readonly ILogger<BillsDueTodayService> _logger;

    public BillsDueTodayService(
        IFinanceRepository repo,
        IUnitOfWork uow,
        ITenantContext tenant,
        PushNotificationService push,
        ILogger<BillsDueTodayService> logger)
    {
        _repo = repo;
        _uow = uow;
        _tenant = tenant;
        _push = push;
        _logger = logger;
    }

    public async Task<bool> SendForCurrentUserAsync(CancellationToken ct, DateTime? utcNow = null)
    {
        if (_tenant.UsuarioId is not Guid userId)
            throw new InvalidOperationException("Tenant is required.");

        var local = BillsDueTodayCopy.BrazilLocal(utcNow ?? DateTime.UtcNow);
        if (!BillsDueTodayCopy.InSendWindow(local))
            return false;

        var ym = Conora.Domain.Services.Competence.From(local);
        var code = BillsDueTodayCopy.Code(local.Day);
        if (await _repo.AnyAsync<AlertSeen>(s => s.CompetenceYm == ym && s.Code == code, ct))
            return false;

        var names = await DueNamesAsync(ym, local, ct);
        if (names.Count == 0)
            return false;

        try
        {
            await _push.SendAsync(
                new SendPushRequest(
                    BillsDueTodayCopy.Title,
                    BillsDueTodayCopy.Body(names),
                    new Dictionary<string, string>
                    {
                        ["type"] = "bills_due_today",
                        ["route"] = BillsDueTodayCopy.Route(ym),
                        ["competenceYm"] = ym
                    },
                    [userId]),
                ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Bills-due push failed for {UserId} on {Day}", userId, local.Date);
            return false;
        }

        _repo.Add(AlertSeen.Mark(ym, code, null, DateTime.UtcNow));
        await _uow.SaveChangesAsync(ct);
        return true;
    }

    private async Task<List<string>> DueNamesAsync(string ym, DateTime local, CancellationToken ct)
    {
        var budget = (await _repo.ListAsync<Budget>(b => b.CompetenceYm == ym, ct)).FirstOrDefault();
        if (budget is null)
            return [];

        var lines = await _repo.ListAsync<BudgetLine>(
            l => l.BudgetId == budget.Id && l.ExpenseDay != null, ct);
        var dueIds = lines
            .Where(l => l.ExpenseDay is int day && BillsDueTodayCopy.IsDueOn(local.Year, local.Month, day, local.Day))
            .Select(l => l.CategoryId)
            .Distinct()
            .ToList();
        if (dueIds.Count == 0)
            return [];

        var categories = await _repo.ListAsync<Category>(
            c => dueIds.Contains(c.Id) && c.IsActive && !c.IsPendingReview, ct);

        return categories
            .Select(c => c.Name.Trim())
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.Create(PtBr, ignoreCase: true))
            .ToList();
    }
}
