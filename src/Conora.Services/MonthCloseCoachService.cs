using System.Globalization;
using Conora.Domain.Entities;
using Conora.Domain.Enums;
using Conora.Domain.Ports;
using Conora.Domain.Services;
using Conora.Repository.Interface;
using Conora.Services.Contracts;
using Conora.Services.Engagement;
using Microsoft.Extensions.Logging;

namespace Conora.Services;

/// <summary>
/// After month close: one conversational insight to the bell + push. Does not stage debts.
/// </summary>
public sealed class MonthCloseCoachService
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private readonly BudgetService _budgets;
    private readonly PendingDebtService _debts;
    private readonly IFinanceRepository _repo;
    private readonly IUnitOfWork _uow;
    private readonly ITenantContext _tenant;
    private readonly EngagementDispatchService _gate;
    private readonly EngagementPeerDispatch _peers;
    private readonly FamilyGroupService _family;
    private readonly ILogger<MonthCloseCoachService> _logger;

    public MonthCloseCoachService(
        BudgetService budgets,
        PendingDebtService debts,
        IFinanceRepository repo,
        IUnitOfWork uow,
        ITenantContext tenant,
        EngagementDispatchService gate,
        EngagementPeerDispatch peers,
        FamilyGroupService family,
        ILogger<MonthCloseCoachService> logger)
    {
        _budgets = budgets;
        _debts = debts;
        _repo = repo;
        _uow = uow;
        _tenant = tenant;
        _gate = gate;
        _peers = peers;
        _family = family;
        _logger = logger;
    }

    /// <summary>Tells every group member the month was closed. Alone, only the person who closed it.</summary>
    public async Task NotifyClosedAsync(string competenceYm, CancellationToken ct)
    {
        var ym = Competence.Require(competenceYm);
        var body = $"O orçamento de {MonthLabel(ym)} foi fechado. Quer ver o Raio-X da Vida Financeira?";
        var data = new Dictionary<string, string>
        {
            ["route"] = "/raio-x?competenceYm=" + Uri.EscapeDataString(ym),
            ["competenceYm"] = ym
        };

        try
        {
            // Closer just finished the flow — allow even if the app is open.
            await _gate.TrySendAsync(
                new EngagementSendRequest(
                    EngagementKind.MonthClosed,
                    "Conora",
                    body,
                    "month_closed",
                    data,
                    AllowWhenOpenedToday: true),
                ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Month-closed push failed for {CompetenceYm}", ym);
        }

        try
        {
            var recipients = await _family.GetReadableUsuarioIdsAsync(ct, SharingScope.Family);
            var others = _tenant.UsuarioId is Guid self
                ? recipients.Where(id => id != self).ToList()
                : recipients.ToList();

            foreach (var recipientId in others)
            {
                // Others: respect their gate (already opened today → skip).
                await _peers.TrySendAsAsync(
                    recipientId,
                    new EngagementSendRequest(
                        EngagementKind.MonthClosed,
                        "Conora",
                        body,
                        "month_closed",
                        data),
                    ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Month-closed family push failed for {CompetenceYm}", ym);
        }
    }

    public async Task NotifyIfNeededAsync(string competenceYm, CancellationToken ct)
    {
        var ym = Competence.Require(competenceYm);
        var already = await _repo.AnyAsync<AlertSeen>(
            s => s.CompetenceYm == ym && s.Code == MonthCloseCoach.SentCode, ct);
        if (already)
            return;

        var budget = await _budgets.GetAsync(ym, ct);
        var previousYm = Competence.AddMonths(ym, -1);
        var previousActuals = await _budgets.GetActualsAsync(previousYm, ct);
        var insight = MonthCloseCoach.Pick(
            MonthLabel(ym),
            MonthCloseCoach.FromBudget(budget),
            previousActuals,
            PtBr);
        if (insight is null)
            return;

        _repo.Add(AlertSeen.Mark(ym, MonthCloseCoach.SentCode, null, DateTime.UtcNow));
        await _uow.SaveChangesAsync(ct);

        try
        {
            await _gate.TrySendAsync(
                new EngagementSendRequest(
                    EngagementKind.MonthClosed,
                    "Conora",
                    PushBody(insight),
                    $"month_coach_{insight.Kind}",
                    new Dictionary<string, string>
                    {
                        ["competenceYm"] = ym,
                        ["code"] = MonthCloseCoach.AlertCode,
                        ["kind"] = insight.Kind.ToString(),
                        ["route"] = "/raio-x?competenceYm=" + Uri.EscapeDataString(ym)
                    },
                    AllowWhenOpenedToday: true),
                ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Month-close coach push failed for {CompetenceYm}", ym);
        }
    }

    public async Task<MonthClosePreviewSummaryResponse> GetClosePreviewSummaryAsync(
        string competenceYm,
        CancellationToken ct)
    {
        var ym = Competence.Require(competenceYm);
        var budget = await _budgets.GetAsync(ym, ct);
        var gaps = await _debts.ListGapsAsync(ym, ct);
        var openGaps = gaps.Where(g => !g.AlreadyRegistered).ToList();
        var previousYm = Competence.AddMonths(ym, -1);
        var previousActuals = await _budgets.GetActualsAsync(previousYm, ct);
        var summary = MonthCloseCoach.BuildPreviewSummary(
            MonthLabel(ym),
            budget.TotalPlanned,
            budget.TotalActual,
            MonthCloseCoach.FromBudget(budget),
            openGaps.Count,
            openGaps.Sum(g => g.OpenAmount),
            previousActuals,
            PtBr);
        return new MonthClosePreviewSummaryResponse(ym, summary);
    }

    public async Task<AlertResponse?> BuildAlertAsync(string competenceYm, Func<string, Guid?, bool> isSeen, CancellationToken ct)
    {
        var ym = Competence.Require(competenceYm);
        var lockRow = await _repo.FirstOrDefaultAsync<MonthLock>(m => m.CompetenceYm == ym, ct, track: false);
        if (lockRow is not { IsClosed: true })
            return null;

        var budget = await _budgets.GetAsync(ym, ct);
        var previousYm = Competence.AddMonths(ym, -1);
        var previousActuals = await _budgets.GetActualsAsync(previousYm, ct);
        var insight = MonthCloseCoach.Pick(
            MonthLabel(ym),
            MonthCloseCoach.FromBudget(budget),
            previousActuals,
            PtBr);
        if (insight is null)
            return null;

        return new AlertResponse(
            MonthCloseCoach.AlertCode,
            "Attention",
            insight.Message,
            insight.CategoryId,
            Seen: isSeen(MonthCloseCoach.AlertCode, insight.CategoryId));
    }

    private static string MonthLabel(string ym)
    {
        if (!DateTime.TryParseExact(ym + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date))
            return ym;
        var name = date.ToString("MMMM/yyyy", PtBr);
        return char.ToUpper(name[0], PtBr) + name[1..];
    }

    private static string PushBody(MonthCloseCoach.Insight insight) => insight.Kind switch
    {
        MonthCloseCoach.Kind.Overrun =>
            "Uma categoria passou do planejado. Quer olhar no Raio-X da Vida Financeira?",
        MonthCloseCoach.Kind.Unposted =>
            "Uma categoria ficou sem lançamento no mês. Quer conferir no Raio-X da Vida Financeira?",
        MonthCloseCoach.Kind.Anomaly =>
            "Uma categoria mudou bastante em relação ao mês anterior. Quer olhar no Raio-X?",
        _ => "O mês fechou. Quer ver o Raio-X da Vida Financeira?"
    };
}
