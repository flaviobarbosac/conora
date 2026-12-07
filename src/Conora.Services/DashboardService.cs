using System.Globalization;
using System.Text;
using Conora.Domain.Entities;
using Conora.Domain.Enums;
using Conora.Domain.Ports;
using Conora.Domain.Services;
using Conora.Repository.Interface;
using Conora.Services.Contracts;

namespace Conora.Services;

public sealed class DashboardService
{
    private sealed record Totals(
        decimal Income, decimal Received, decimal Expense, decimal Contributions, decimal CardPurchases, decimal ProjectContributions);

    private readonly IFinanceRepository _repo;
    private readonly MonthService _months;
    private readonly BudgetService _budgets;
    private readonly CategoryService _categories;
    private readonly FamilyGroupService _family;
    private readonly IUnitOfWork _uow;
    private readonly IWhatsAppMessenger _whatsApp;
    private readonly IConsultantScope _scope;
    private readonly MonthCloseCoachService _monthCloseCoach;

    public DashboardService(
        IFinanceRepository repo,
        MonthService months,
        BudgetService budgets,
        CategoryService categories,
        FamilyGroupService family,
        IUnitOfWork uow,
        IWhatsAppMessenger whatsApp,
        IConsultantScope scope,
        MonthCloseCoachService monthCloseCoach)
    {
        _repo = repo;
        _months = months;
        _budgets = budgets;
        _categories = categories;
        _family = family;
        _uow = uow;
        _whatsApp = whatsApp;
        _scope = scope;
        _monthCloseCoach = monthCloseCoach;
    }

    public async Task<DashboardResponse> GetAsync(string competenceYm, CancellationToken ct)
    {
        var ym = Competence.Require(competenceYm);
        _scope.Ensure(ym);
        var totals = await ComputeTotalsAsync(ym, ct);
        var month = await _months.GetAsync(ym, ct);
        var accounts = await _repo.ListAsync<Account>(a => !a.IsArchived, ct);
        var alerts = await BuildAlertsAsync(ym, totals, ct);

        return new DashboardResponse(
            ym,
            month.IsClosed,
            totals.Income,
            totals.Received,
            totals.Expense,
            totals.Income - totals.Expense,
            totals.Contributions,
            totals.CardPurchases,
            totals.ProjectContributions,
            accounts.Sum(a => a.Balance),
            alerts);
    }

    public Task<IReadOnlyList<AlertResponse>> GetAlertsAsync(string competenceYm, CancellationToken ct)
    {
        var ym = Competence.Require(competenceYm);
        _scope.Ensure(ym);
        return GetAlertsCoreAsync(ym, ct);
    }

    public async Task MarkAlertsSeenAsync(MarkAlertsSeenRequest request, CancellationToken ct)
    {
        var ym = Competence.Require(request.CompetenceYm);
        _scope.Ensure(ym);
        if (request.Items.Count == 0)
            return;

        var existing = await _repo.ListAsync<AlertSeen>(
            s => s.CompetenceYm == ym, ct, track: true);
        var now = DateTime.UtcNow;
        foreach (var item in request.Items)
        {
            if (string.IsNullOrWhiteSpace(item.Code))
                continue;
            var code = item.Code.Trim();
            if (existing.Any(s => s.Code == code && s.CategoryId == item.CategoryId))
                continue;
            var row = AlertSeen.Mark(ym, code, item.CategoryId, now);
            _repo.Add(row);
            existing.Add(row);
        }

        await _uow.SaveChangesAsync(ct);
    }

    public async Task<MonthlyReportResponse> GetReportAsync(string competenceYm, CancellationToken ct)
    {
        var ym = Competence.Require(competenceYm);
        var summary = await GetAsync(ym, ct);

        var actuals = await _budgets.GetActualsAsync(ym, ct);
        var names = (await _categories.ListAsync(null, true, true, ct)).ToDictionary(c => c.Id, c => c.Name);
        var ByAccount = actuals
            .Select(kv => new CategoryTotalResponse(kv.Key, names.GetValueOrDefault(kv.Key, "—"), kv.Value))
            .OrderByDescending(c => c.Amount)
            .ToList();

        var previousYm = Competence.AddMonths(ym, -1);
        var previous = await ComputeTotalsAsync(previousYm, ct);
        return new MonthlyReportResponse(
            summary,
            ByAccount,
            previousYm,
            previous.Expense,
            summary.ExpenseTotal - previous.Expense,
            previous.Income - previous.Expense);
    }

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>CSV of the month's movement (all entries when no competence is given). Read-only, allowed in read-only plans.</summary>
    public async Task<ExportFile> ExportEntriesAsync(string? competenceYm, CancellationToken ct)
    {
        var ym = string.IsNullOrWhiteSpace(competenceYm) ? null : Competence.Require(competenceYm);
        if (ym is not null)
            _scope.Ensure(ym);
        var entries = await _repo.ListAsync<Entry>(e => ym == null || e.CompetenceYm == ym, ct);
        var categories = (await _categories.ListAsync(null, true, true, ct)).ToDictionary(c => c.Id, c => c.Name);
        var accounts = (await _repo.ListAsync<Account>(null, ct)).ToDictionary(a => a.Id, a => a.Name);
        var members = (await _repo.ListAsync<FamilyMember>(null, ct)).ToDictionary(m => m.Id, m => m.Name);

        var sb = new StringBuilder();
        AppendConoraHeader(sb, ym ?? Competence.TodayYm());
        sb.AppendLine("Data;Competência;Tipo;Valor;Conta;Conta destino;Categoria;Membro;Descrição");
        foreach (var e in entries.OrderBy(e => e.OccurredAt))
        {
            var categoryName = e.CategoryId is Guid k ? categories.GetValueOrDefault(k) : null;
            sb.AppendLine(string.Join(';',
                e.OccurredAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                e.CompetenceYm,
                TypeLabel(e.Type),
                MoneyCsv(e.Amount),
                Cell(e.AccountId is Guid a ? accounts.GetValueOrDefault(a) : null),
                Cell(e.ContraAccountId is Guid c ? accounts.GetValueOrDefault(c) : null),
                Cell(categoryName),
                Cell(e.MemberId is Guid m ? members.GetValueOrDefault(m) : null),
                Cell(EntryDescription(e.Description, categoryName))));
        }

        return ToFile($"movimento-{ym ?? "completo"}.csv", sb.ToString());
    }

    public async Task<ExportFile> ExportSummaryAsync(string competenceYm, CancellationToken ct)
    {
        var ym = Competence.Require(competenceYm);
        var report = await GetReportAsync(ym, ct);
        var s = report.Summary;
        var entries = await _repo.ListAsync<Entry>(e => e.CompetenceYm == ym, ct);
        var categories = (await _categories.ListAsync(null, true, true, ct)).ToDictionary(c => c.Id, c => c.Name);

        var sb = new StringBuilder();
        AppendConoraHeader(sb, ym);
        sb.AppendLine("Item;Valor");
        void Line(string label, decimal value) => sb.AppendLine($"{label};{MoneyCsv(value)}");
        Line("Renda", s.IncomeTotal);
        Line("Despesa", s.ExpenseTotal);
        Line("Resultado", s.Result);
        Line("Contribuições/Doações", s.ContributionsTotal);
        Line("Compras no cartão", s.CardPurchasesTotal);
        Line("Aportes em projetos", s.ProjectContributionsTotal);
        sb.AppendLine();
        sb.AppendLine("Data;Tipo;Categoria;Descrição;Valor");
        foreach (var e in entries.OrderBy(e => e.OccurredAt))
        {
            var categoryName = e.CategoryId is Guid k ? categories.GetValueOrDefault(k) : null;
            sb.AppendLine(string.Join(';',
                e.OccurredAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                TypeLabel(e.Type),
                Cell(categoryName),
                Cell(EntryDescription(e.Description, categoryName)),
                MoneyCsv(e.Amount)));
        }

        return ToFile($"resumo-{ym}.csv", sb.ToString());
    }

    public async Task<ExportFile> ExportReportXlsxAsync(string competenceYm, CancellationToken ct)
    {
        var ym = Competence.Require(competenceYm);
        var report = await GetReportAsync(ym, ct);
        var entries = await _repo.ListAsync<Entry>(e => e.CompetenceYm == ym, ct);
        var categories = (await _categories.ListAsync(null, true, true, ct)).ToDictionary(c => c.Id, c => c.Name);
        var accounts = (await _repo.ListAsync<Account>(null, ct)).ToDictionary(a => a.Id, a => a.Name);
        var members = (await _repo.ListAsync<FamilyMember>(null, ct)).ToDictionary(m => m.Id, m => m.Name);

        var rows = entries
            .OrderBy(e => e.OccurredAt)
            .Select(e =>
            {
                var categoryName = e.CategoryId is Guid categoryId ? categories.GetValueOrDefault(categoryId) : null;
                return new ReportEntryRow(
                    e.OccurredAt,
                    e.CompetenceYm,
                    TypeLabel(e.Type),
                    e.Amount,
                    e.AccountId is Guid accountId ? accounts.GetValueOrDefault(accountId) : null,
                    e.ContraAccountId is Guid contraId ? accounts.GetValueOrDefault(contraId) : null,
                    categoryName,
                    e.MemberId is Guid memberId ? members.GetValueOrDefault(memberId) : null,
                    EntryDescription(e.Description, categoryName));
            })
            .ToList();

        var bytes = ReportWorkbookBuilder.Build(ym, report, rows, LgpdExportWorkbookBuilder.LoadLogo());
        return new ExportFile(
            $"relatorio-{ym}.xlsx",
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            bytes);
    }

    internal static void AppendConoraHeader(StringBuilder sb, string competenceYm)
    {
        sb.AppendLine("Conora");
        sb.AppendLine(ReportWorkbookBuilder.Title(competenceYm));
        sb.AppendLine();
    }

    internal static string MoneyCsv(decimal value) => value.ToString("0.00", PtBr);

    internal static string EntryDescription(string? description, string? categoryName)
    {
        var text = description?.Trim();
        return string.IsNullOrEmpty(text) ? (categoryName ?? "Lançamento") : text;
    }

    private static string TypeLabel(EntryType type) => type switch
    {
        EntryType.Income => "Receita",
        EntryType.Expense => "Despesa",
        EntryType.Transfer => "Transferência",
        EntryType.Contribution => "Contribuição",
        EntryType.CardPayment => "Pagamento de cartão",
        EntryType.ProjectContribution => "Aporte em projeto",
        _ => type.ToString()
    };

    private async Task<IReadOnlyList<AlertResponse>> GetAlertsCoreAsync(string ym, CancellationToken ct)
    {
        var totals = await ComputeTotalsAsync(ym, ct);
        return await BuildAlertsAsync(ym, totals, ct);
    }

    /// <summary>
    /// Income = diagnosis net spendable (once per source) + income entries not tied to a diagnosed source.
    /// Entries linked to a source in the same competence only confirm cash and are never summed again.
    /// Transfers, card payments and project contributions never touch the monthly result.
    /// </summary>
    private async Task<Totals> ComputeTotalsAsync(string ym, CancellationToken ct)
    {
        var scope = await _family.ResolveSharingScopeAsync(SharingScope.Family, ct);
        var userIds = await _family.GetReadableUsuarioIdsAsync(ct, scope);
        var multi = userIds.Count > 1;
        var familyCategoryIds = (await _repo.ListForUsuariosAsync<Category>(
                userIds, c => !c.IsPendingReview && c.Level == CategoryLevel.Analytical, ct))
            .Select(c => c.Id)
            .ToHashSet();

        // Diagnosis (IncomeSource) stays personal: list/sum own sources; peers only contribute
        // anonymized NetSpendable to the family total — never uncategorizadas do outro.
        var selfId = _family.RequireUserId();
        var ownSources = await _repo.ListAsync<IncomeSource>(s => s.CompetenceYm == ym, ct);
        var sourceIds = ownSources.Select(s => s.Id).ToHashSet();
        decimal peerSpendable = 0m;
        if (multi)
        {
            var peerIds = userIds.Where(id => id != selfId).ToList();
            if (peerIds.Count > 0)
            {
                peerSpendable = (await _repo.ListForUsuariosAsync<IncomeSource>(
                        peerIds, s => s.CompetenceYm == ym, ct))
                    .Sum(s => s.NetSpendable);
            }
        }

        var incomes = multi
            ? await _repo.ListForUsuariosAsync<Entry>(
                userIds,
                e => e.CompetenceYm == ym
                     && e.Type == EntryType.Income
                     && (
                         (e.CategoryId != null && familyCategoryIds.Contains(e.CategoryId.Value))
                         || (e.UsuarioId == selfId && e.CategoryId == null)),
                ct)
            : await _repo.ListAsync<Entry>(
                e => e.CompetenceYm == ym
                     && e.Type == EntryType.Income
                     && (e.CategoryId == null || familyCategoryIds.Contains(e.CategoryId.Value)),
                ct);

        var extra = incomes.Where(e => e.IncomeSourceId is null || !sourceIds.Contains(e.IncomeSourceId.Value)).Sum(e => e.Amount);
        var income = ownSources.Sum(s => s.NetSpendable) + peerSpendable + extra;

        decimal expenses;
        decimal contributions;
        decimal cardPurchases;
        decimal projects;
        if (multi)
        {
            expenses = (await _repo.ListForUsuariosAsync<Entry>(
                userIds,
                e => e.CompetenceYm == ym
                     && e.Type == EntryType.Expense
                     && e.CategoryId != null
                     && familyCategoryIds.Contains(e.CategoryId.Value),
                ct)).Sum(e => e.Amount);
            contributions = (await _repo.ListForUsuariosAsync<Entry>(
                userIds,
                e => e.CompetenceYm == ym
                     && e.Type == EntryType.Contribution
                     && e.CategoryId != null
                     && familyCategoryIds.Contains(e.CategoryId.Value),
                ct)).Sum(e => e.Amount);
            cardPurchases = (await _repo.ListForUsuariosAsync<CardPurchase>(
                userIds,
                p => p.FirstInvoiceYm.CompareTo(CardPurchase.InvoiceWindowStart(ym)) >= 0
                     && p.FirstInvoiceYm.CompareTo(ym) <= 0
                     && familyCategoryIds.Contains(p.CategoryId),
                ct)).Sum(p => p.AmountInCompetence(ym));
            projects = (await _repo.ListForUsuariosAsync<Entry>(
                userIds,
                e => e.CompetenceYm == ym
                     && e.Type == EntryType.ProjectContribution
                     && e.CategoryId != null
                     && familyCategoryIds.Contains(e.CategoryId.Value),
                ct)).Sum(e => e.Amount);
        }
        else
        {
            expenses = await _repo.SumAsync<Entry>(
                e => e.CompetenceYm == ym
                     && e.Type == EntryType.Expense
                     && e.CategoryId != null
                     && familyCategoryIds.Contains(e.CategoryId.Value),
                e => e.Amount, ct);
            contributions = await _repo.SumAsync<Entry>(
                e => e.CompetenceYm == ym
                     && e.Type == EntryType.Contribution
                     && e.CategoryId != null
                     && familyCategoryIds.Contains(e.CategoryId.Value),
                e => e.Amount, ct);
            cardPurchases = (await _repo.ListAsync<CardPurchase>(
                p => p.FirstInvoiceYm.CompareTo(CardPurchase.InvoiceWindowStart(ym)) >= 0
                     && p.FirstInvoiceYm.CompareTo(ym) <= 0
                     && familyCategoryIds.Contains(p.CategoryId),
                ct)).Sum(p => p.AmountInCompetence(ym));
            projects = await _repo.SumAsync<Entry>(
                e => e.CompetenceYm == ym
                     && e.Type == EntryType.ProjectContribution
                     && e.CategoryId != null
                     && familyCategoryIds.Contains(e.CategoryId.Value),
                e => e.Amount, ct);
        }

        return new Totals(income, incomes.Sum(e => e.Amount), expenses + contributions + cardPurchases, contributions, cardPurchases, projects);
    }

    private async Task<IReadOnlyList<AlertResponse>> BuildAlertsAsync(string ym, Totals totals, CancellationToken ct)
    {
        var alerts = new List<AlertResponse>();
        var seen = await _repo.ListAsync<AlertSeen>(s => s.CompetenceYm == ym, ct, track: false);
        bool IsSeen(string code, Guid? categoryId) =>
            seen.Any(s => s.Code == code && s.CategoryId == categoryId);

        var ownerId = await _family.GetBudgetOwnerUsuarioIdAsync(ct);
        var selfId = _family.RequireUserId();
        if (ownerId == selfId)
        {
            var pendingCount = await _repo.CountAsync<Category>(
                c => c.IsPendingReview && !c.IsSystem && c.Level == CategoryLevel.Analytical, ct);
            if (pendingCount > 0)
            {
                const string code = "CATEGORY_PENDING_REVIEW";
                alerts.Add(new AlertResponse(
                    code,
                    "Exceeded",
                    pendingCount == 1
                        ? "Urgente: revise 1 categoria sob análise para lançar corretamente."
                        : $"Urgente: revise {pendingCount} categorias sob análise para lançar corretamente.",
                    Seen: IsSeen(code, null)));
            }

            await TryAddMonthCloseAlertAsync(ym, alerts, IsSeen, ct);
        }

        var coachAlert = await _monthCloseCoach.BuildAlertAsync(ym, IsSeen, ct);
        if (coachAlert is not null)
            alerts.Add(coachAlert);

        var budget = await _budgets.GetAsync(ym, ct);
        foreach (var line in budget.Lines.Where(l => l.Status != "Ok"))
        {
            // Extra income is not a problem. Do not raise the red overrun alert for it.
            if (line.Section == CategorySection.Income && line.Status == "Exceeded")
                continue;

            var code = $"BUDGET_{line.Status.ToUpperInvariant()}";
            alerts.Add(new AlertResponse(
                code,
                line.Status,
                MessageFor(line.Status, $"conta {line.CategoryName}", line.Percent),
                line.CategoryId,
                line.Percent,
                IsSeen(code, line.CategoryId)));
        }

        var cards = await _repo.ListAsync<CreditCard>(null, ct);
        var unpaid = await _repo.ListAsync<CardInvoice>(i => i.Status != InvoiceStatus.Paid, ct);
        foreach (var card in cards.Where(c => c.LimitTotal > 0))
        {
            var used = unpaid.Where(i => i.CreditCardId == card.Id).Sum(i => i.Total);
            var (percent, status) = BudgetService.Evaluate(card.LimitTotal, used);
            if (status != "Ok")
            {
                const string code = "CARD_LIMIT";
                alerts.Add(new AlertResponse(
                    code,
                    status,
                    MessageFor(status, $"Limite do cartão {card.Name}", percent),
                    null,
                    percent,
                    IsSeen(code, null)));
            }
        }

        if (totals.Income - totals.Expense < 0)
        {
            const string code = "NEGATIVE_RESULT";
            alerts.Add(new AlertResponse(
                code,
                "Attention",
                "As despesas do mês superam a receita.",
                Seen: IsSeen(code, null)));
        }

        return alerts;
    }

    private async Task TryAddMonthCloseAlertAsync(
        string currentYm,
        List<AlertResponse> alerts,
        Func<string, Guid?, bool> isSeen,
        CancellationToken ct)
    {
        if (!MonthCloseReminder.IsActive(DateTime.UtcNow))
            return;

        var previousYm = Competence.AddMonths(currentYm, -1);
        var previous = await _months.GetAsync(previousYm, ct);
        if (previous.IsClosed)
            return;

        const string code = "MONTH_CLOSE_PENDING";
        var message =
            $"Feche o mês {previousYm} até o dia 5. O fechamento fica em Orçamento / Fechar mês.";
        alerts.Add(new AlertResponse(code, "Attention", message, Seen: isSeen(code, null)));

        await TryNotifyMonthCloseWhatsAppAsync(previousYm, isSeen(code, null), ct);
    }

    private async Task TryNotifyMonthCloseWhatsAppAsync(string previousYm, bool alreadySeen, CancellationToken ct)
    {
        if (alreadySeen || !_whatsApp.IsConfigured)
            return;
        if (!await _family.AllowsWhatsAppNoticesAsync(ct))
            return;

        const string waCode = "MONTH_CLOSE_WA";
        var waSeen = await _repo.AnyAsync<AlertSeen>(
            s => s.CompetenceYm == previousYm && s.Code == waCode, ct);
        if (waSeen)
            return;

        var link = await _repo.FirstOrDefaultAsync<WhatsAppLink>(_ => true, ct, track: false);
        if (link is null || string.IsNullOrWhiteSpace(link.PhoneE164))
            return;

        try
        {
            await _whatsApp.SendTextAsync(
                link.PhoneE164,
                $"Conora: feche o mês {previousYm} até o dia 5. Abra Orçamento → Fechar mês.",
                ct);
            _repo.Add(AlertSeen.Mark(previousYm, waCode, null, DateTime.UtcNow));
            await _uow.SaveChangesAsync(ct);
        }
        catch
        {
            // Bell alert remains even if WhatsApp fails.
        }
    }

    private static string MessageFor(string status, string subject, decimal? percent) => status switch
    {
        "Attention" => $"{subject}: {percent:0.#}% usado. Atenção.",
        "Limit" => $"{subject}: 100% usado. Limite atingido.",
        _ => percent is null ? $"{subject}: gasto sem valor planejado." : $"{subject}: {percent:0.#}% usado. Limite ultrapassado."
    };

    /// <summary>Neutralizes spreadsheet formula injection and CSV delimiters in free text.</summary>
    private static string Cell(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var text = value.Replace('\r', ' ').Replace('\n', ' ');
        if ("=+-@\t".Contains(text[0]))
            text = "'" + text;

        return text.Contains(';') || text.Contains('"') ? $"\"{text.Replace("\"", "\"\"")}\"" : text;
    }

    private static ExportFile ToFile(string name, string csv)
    {
        var preamble = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(csv);
        return new ExportFile(name, "text/csv; charset=utf-8", preamble.Concat(body).ToArray());
    }
}
