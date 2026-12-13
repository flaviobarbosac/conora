using System.Globalization;
using Conora.Domain.Entities;
using Conora.Domain.Enums;
using Conora.Domain.Ports;
using Conora.Domain.Services;
using Conora.Repository.Interface;
using Conora.Services.Engagement;
using Microsoft.Extensions.Logging;

namespace Conora.Services;

/// <summary>
/// Once per due day, from 08:00 in the user's timezone, one push for categories due in two days.
/// </summary>
public sealed class BillsDueTodayService
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private readonly IFinanceRepository _repo;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;
    private readonly ITenantContext _tenant;
    private readonly EngagementDispatchService _gate;
    private readonly ILogger<BillsDueTodayService> _logger;

    public BillsDueTodayService(
        IFinanceRepository repo,
        IUserRepository users,
        IUnitOfWork uow,
        ITenantContext tenant,
        EngagementDispatchService gate,
        ILogger<BillsDueTodayService> logger)
    {
        _repo = repo;
        _users = users;
        _uow = uow;
        _tenant = tenant;
        _gate = gate;
        _logger = logger;
    }

    public async Task<bool> SendForCurrentUserAsync(CancellationToken ct, DateTime? utcNow = null)
    {
        if (_tenant.UsuarioId is not Guid userId)
            throw new InvalidOperationException("Tenant is required.");

        var now = utcNow ?? DateTime.UtcNow;
        var user = await _users.FindActiveByIdAsync(userId, ct);
        if (user is null)
            return false;

        var local = UserTimeZone.ToLocal(now, user.TimeZoneId);
        if (local.Hour < BillsDueTodayCopy.SendFromHour)
            return false;

        var target = local.Date.AddDays(BillsDueTodayCopy.DaysAhead);
        var ym = Competence.From(target);
        var code = BillsDueTodayCopy.Code(target.Year, target.Month, target.Day);
        if (await _repo.AnyAsync<AlertSeen>(s => s.CompetenceYm == ym && s.Code == code, ct))
            return false;

        var names = await DueNamesAsync(ym, local, target, ct);
        if (names.Count == 0)
            return false;

        var body = BillsDueTodayCopy.Body(names);
        var sent = await _gate.TrySendAsync(
            new EngagementSendRequest(
                EngagementKind.BillDueSoon,
                BillsDueTodayCopy.Title,
                body,
                code,
                new Dictionary<string, string>
                {
                    ["type"] = "bills_due_soon",
                    ["route"] = BillsDueTodayCopy.Route(ym),
                    ["competenceYm"] = ym
                }),
            ct,
            now);

        if (!sent)
            return false;

        _repo.Add(AlertSeen.Mark(ym, code, null, DateTime.UtcNow));
        await _uow.SaveChangesAsync(ct);
        return true;
    }

    private async Task<List<string>> DueNamesAsync(string ym, DateTime local, DateTime target, CancellationToken ct)
    {
        var budget = (await _repo.ListAsync<Budget>(b => b.CompetenceYm == ym, ct)).FirstOrDefault();
        if (budget is null)
            return [];

        var lines = await _repo.ListAsync<BudgetLine>(
            l => l.BudgetId == budget.Id && l.ExpenseDay != null, ct);
        var dueIds = lines
            .Where(l => l.ExpenseDay is int day
                        && BillsDueTodayCopy.IsDueInTwoDays(target.Year, target.Month, day, local))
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
