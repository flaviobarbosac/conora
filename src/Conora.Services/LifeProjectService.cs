using Conora.Domain.Entities;
using Conora.Domain.Enums;
using Conora.Domain.Exceptions;
using Conora.Domain.Ports;
using Conora.Domain.Services;
using Conora.Repository.Interface;
using Conora.Services.Contracts;

namespace Conora.Services;

public sealed class LifeProjectService
{
    private readonly IFinanceRepository _repo;
    private readonly IUnitOfWork _uow;
    private readonly PlanService _plan;
    private readonly EntryService _entries;
    private readonly FamilyGroupService _family;
    private readonly CategoryService _categories;
    private readonly BudgetService _budgets;
    private readonly MonthService _months;
    private readonly ITenantContext _tenant;

    public LifeProjectService(
        IFinanceRepository repo,
        IUnitOfWork uow,
        PlanService plan,
        EntryService entries,
        FamilyGroupService family,
        CategoryService categories,
        BudgetService budgets,
        MonthService months,
        ITenantContext tenant)
    {
        _repo = repo;
        _uow = uow;
        _plan = plan;
        _entries = entries;
        _family = family;
        _categories = categories;
        _budgets = budgets;
        _months = months;
        _tenant = tenant;
    }

    public async Task<IReadOnlyList<LifeProjectResponse>> ListAsync(CancellationToken ct)
    {
        var self = _tenant.UsuarioId ?? throw new ForbiddenException("Usuário não autenticado.");
        var own = await _repo.ListAsync<LifeProject>(null, ct);
        var peers = await _family.GetReadableUsuarioIdsAsync(ct);
        var groupProjects = peers.Count > 1
            ? await _repo.ListForUsuariosAsync<LifeProject>(
                peers,
                p => p.UsuarioId != self && p.Scope == LifeProjectScope.Group, ct)
            : [];

        var accounts = (await _categories.ListAsync(CategorySection.LifeProject, true, false, ct))
            .ToDictionary(c => c.Id);
        var projects = own.Concat(groupProjects).OrderBy(p => p.DueDate).ThenBy(p => p.Name).ToList();
        var assets = await LoadLinkedAssetsAsync(projects.Select(p => p.Id), ct);
        return projects.Select(p => ToResponse(p, self, accounts, assets)).ToList();
    }

    public async Task<LifeProjectResponse> GetAsync(Guid id, CancellationToken ct)
    {
        var self = _tenant.UsuarioId ?? throw new ForbiddenException("Usuário não autenticado.");
        var project = await RequireVisibleAsync(id, ct, track: false);
        var accounts = (await _categories.ListAsync(CategorySection.LifeProject, true, false, ct))
            .ToDictionary(c => c.Id);
        var assets = await LoadLinkedAssetsAsync([project.Id], ct);
        return ToResponse(project, self, accounts, assets);
    }

    public async Task<LifeProjectResponse> CreateAsync(LifeProjectRequest request, CancellationToken ct)
    {
        await _plan.EnsureFullAccessAsync(ct);
        if (request.Scope == LifeProjectScope.Group)
        {
            var peers = await _family.GetReadableUsuarioIdsAsync(ct);
            if (peers.Count < 2)
                throw new ValidationException("scope", "Sem grupo ativo não dá para marcar o projeto como do grupo.");
        }

        var categoryId = await RequireLifeProjectAccountAsync(request.CategoryId, ct);
        await EnsureContributionWindowAsync(request.ContributionStartYm, request.DueDate, previousStartYm: null, ct);
        var project = LifeProject.Create(
            request.Name,
            decimal.Round(request.GoalAmount, 2),
            request.DueDate,
            request.ContributionStartYm,
            categoryId,
            request.Scope,
            request.DetailedDescription);
        _repo.Add(project);
        await _uow.SaveChangesAsync(ct);
        await RebuildBudgetForAccountAsync(project.CategoryId, MonthsOf(project), ct);
        return await GetAsync(project.Id, ct);
    }

    public async Task<LifeProjectResponse> UpdateAsync(Guid id, LifeProjectRequest request, CancellationToken ct)
    {
        await _plan.EnsureFullAccessAsync(ct);
        var self = _tenant.UsuarioId ?? throw new ForbiddenException("Usuário não autenticado.");
        var project = await _repo.FirstOrDefaultAsync<LifeProject>(p => p.Id == id, ct)
                      ?? throw new NotFoundException("Projeto de vida", id);
        if (project.UsuarioId != self)
            throw new ForbiddenException("Só o dono pode editar o projeto.");

        if (decimal.Round(request.GoalAmount, 2) != project.GoalAmount
            || Competence.From(request.DueDate) != Competence.From(project.DueDate)
            || Competence.Require(request.ContributionStartYm, "contributionStartYm") != project.ContributionStartYm
            || request.CategoryId != project.CategoryId)
        {
            throw new ValidationException(
                "goalAmount",
                "Meta, prazo, início do rateio e conta não podem mudar depois da criação. O previsto vem do rateio no orçamento.");
        }

        if (request.Scope == LifeProjectScope.Group)
        {
            var peers = await _family.GetReadableUsuarioIdsAsync(ct);
            if (peers.Count < 2)
                throw new ValidationException("scope", "Sem grupo ativo não dá para marcar o projeto como do grupo.");
        }

        project.Update(
            request.Name,
            project.GoalAmount,
            project.DueDate,
            project.ContributionStartYm,
            project.CategoryId,
            request.Scope,
            request.DetailedDescription);
        await _uow.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        await _plan.EnsureFullAccessAsync(ct);
        var self = _tenant.UsuarioId ?? throw new ForbiddenException("Usuário não autenticado.");
        var project = await _repo.FirstOrDefaultAsync<LifeProject>(p => p.Id == id, ct)
                      ?? throw new NotFoundException("Projeto de vida", id);
        if (project.UsuarioId != self)
            throw new ForbiddenException("Só o dono pode excluir o projeto.");
        var blocked = DeleteBlockedByEntries(await _repo.AnyAsync<Entry>(e => e.LifeProjectId == id, ct));
        if (blocked is not null)
            throw new ValidationException("id", blocked);

        var accountId = project.CategoryId;
        var months = MonthsOf(project);
        _repo.SoftDelete(project);
        await _uow.SaveChangesAsync(ct);
        await RebuildBudgetForAccountAsync(accountId, months, ct);
    }

    /// <summary>A contribution is an entry of type ProjectContribution; the entry service updates the accumulated amount.</summary>
    public async Task<LifeProjectResponse> ContributeAsync(Guid id, ProjectContributionRequest request, CancellationToken ct)
    {
        var project = await RequireVisibleAsync(id, ct, track: false);
        if (request.AccountId is null)
            throw new ValidationException("accountId", "Escolha a conta bancária de origem.");

        var categoryId = request.CategoryId ?? project.CategoryId;
        categoryId = await RequireLifeProjectAccountAsync(categoryId, ct);

        await _entries.CreateAsync(new CreateEntryRequest(
            EntryType.ProjectContribution,
            decimal.Round(request.Amount, 2),
            request.OccurredAt,
            string.IsNullOrWhiteSpace(request.Description) ? "Aporte em projeto de vida" : request.Description,
            AccountId: request.AccountId,
            CategoryId: categoryId,
            LifeProjectId: id), ct);

        return await GetAsync(id, ct);
    }

    private async Task<Guid> RequireLifeProjectAccountAsync(Guid? categoryId, CancellationToken ct)
    {
        if (categoryId is null)
            throw new ValidationException("categoryId", "Escolha a conta do plano de contas para o projeto.");

        var account = await _categories.RequireAnalyticalAsync(categoryId.Value, ct);
        if (account.Section != CategorySection.LifeProject)
            throw new ValidationException("categoryId", "O projeto só aceita contas da seção Projetos de vida.");

        return account.Id;
    }

    private async Task<LifeProject> RequireVisibleAsync(Guid id, CancellationToken ct, bool track = true)
    {
        var self = _tenant.UsuarioId ?? throw new ForbiddenException("Usuário não autenticado.");
        var own = await _repo.FirstOrDefaultAsync<LifeProject>(p => p.Id == id, ct, track);
        if (own is not null)
            return own;

        var peers = await _family.GetReadableUsuarioIdsAsync(ct);
        var project = await _repo.FirstOrDefaultForUsuariosAsync<LifeProject>(peers, p => p.Id == id, ct)
                      ?? throw new NotFoundException("Projeto de vida", id);
        if (project.UsuarioId != self
            && (project.Scope != LifeProjectScope.Group || !await _family.IsInSameGroupAsync(project.UsuarioId, ct)))
            throw new NotFoundException("Projeto de vida", id);
        return project;
    }

    private async Task<Dictionary<Guid, PatrimonyItem>> LoadLinkedAssetsAsync(
        IEnumerable<Guid> projectIds, CancellationToken ct)
    {
        var ids = projectIds.Distinct().ToList();
        if (ids.Count == 0)
            return [];

        var peers = await _family.GetReadableUsuarioIdsAsync(ct);
        var items = await _repo.ListForUsuariosAsync<PatrimonyItem>(
            peers, p => p.LifeProjectId != null && ids.Contains(p.LifeProjectId.Value), ct);
        return items
            .Where(i => i.LifeProjectId is Guid)
            .GroupBy(i => i.LifeProjectId!.Value)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(i => i.Amount).First());
    }

    private static LifeProjectResponse ToResponse(
        LifeProject p,
        Guid self,
        IReadOnlyDictionary<Guid, CategoryResponse> accounts,
        IReadOnlyDictionary<Guid, PatrimonyItem> assets)
    {
        string? accountName = null;
        if (p.CategoryId is Guid aid && accounts.TryGetValue(aid, out var account))
            accountName = account.Name;

        assets.TryGetValue(p.Id, out var asset);
        return new(
            p.Id,
            p.Name,
            p.DetailedDescription,
            p.GoalAmount,
            p.DueDate,
            p.ContributionStartYm,
            p.AccumulatedAmount,
            p.GoalAmount <= 0 ? 0 : Math.Min(100m, decimal.Round(p.AccumulatedAmount / p.GoalAmount * 100, 1)),
            p.Scope,
            p.UsuarioId == self,
            p.CategoryId,
            accountName,
            ResolveHorizon(p.CategoryId, accounts),
            asset?.Id,
            asset?.Name);
    }

    private static string? ResolveHorizon(Guid? categoryId, IReadOnlyDictionary<Guid, CategoryResponse> accounts)
    {
        if (categoryId is not Guid id)
            return null;

        CategoryResponse? current = accounts.GetValueOrDefault(id);
        while (current is not null)
        {
            if (current.Code is "LIFE_SHORT" or "LIFE_MID" or "LIFE_LONG")
            {
                return current.Code switch
                {
                    "LIFE_SHORT" => "short",
                    "LIFE_MID" => "mid",
                    "LIFE_LONG" => "long",
                    _ => null
                };
            }

            current = current.ParentId is Guid parentId ? accounts.GetValueOrDefault(parentId) : null;
        }

        return null;
    }

    /// <summary>
    /// Start may be any month that is still open, including months before the calendar month.
    /// Closed months stay blocked.
    /// </summary>
    private async Task EnsureContributionWindowAsync(
        string contributionStartYm,
        DateTime dueDate,
        string? previousStartYm,
        CancellationToken ct)
    {
        var startYm = Competence.Require(contributionStartYm, "contributionStartYm");
        if (startYm != previousStartYm)
            await _months.EnsureOpenAsync(startYm, ct);

        Competence.RangeInclusive(startYm, Competence.From(dueDate));
    }

    internal const string DeleteBlockedMessage = "Projeto com lançamentos não pode ser excluído.";

    internal static string? DeleteBlockedByEntries(bool hasLinkedEntries)
        => hasLinkedEntries ? DeleteBlockedMessage : null;

    /// <summary>
    /// Monthly parcels for one project. The last month absorbs rounding so the sum equals the goal.
    /// Written to the budget when the project is created.
    /// </summary>
    internal static Dictionary<string, decimal> BuildParcelSchedule(decimal goalAmount, IReadOnlyList<string> months)
    {
        var planned = new Dictionary<string, decimal>(StringComparer.Ordinal);
        if (months.Count == 0 || goalAmount <= 0)
            return planned;

        var parcel = decimal.Round(goalAmount / months.Count, 2);
        var allocated = 0m;
        for (var i = 0; i < months.Count; i++)
        {
            var value = i == months.Count - 1 ? decimal.Round(goalAmount - allocated, 2) : parcel;
            allocated += value;
            if (value > 0)
                planned[months[i]] = value;
        }

        return planned;
    }

    private static IReadOnlyList<string> MonthsOf(LifeProject project)
        => Competence.RangeInclusive(project.ContributionStartYm, Competence.From(project.DueDate));

    /// <summary>
    /// Rebuilds planned BudgetLines for a category by summing monthly parcels of all active projects on it.
    /// </summary>
    private async Task RebuildBudgetForAccountAsync(
        Guid? categoryId,
        IReadOnlyList<string>? seedMonths,
        CancellationToken ct)
    {
        if (categoryId is not Guid accountId)
            return;

        var projects = await _repo.ListAsync<LifeProject>(p => p.CategoryId == accountId, ct);
        var plannedByMonth = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var item in projects)
        {
            foreach (var (ym, value) in BuildParcelSchedule(item.GoalAmount, MonthsOf(item)))
                plannedByMonth[ym] = plannedByMonth.GetValueOrDefault(ym) + value;
        }

        var allMonths = (seedMonths ?? []).Concat(plannedByMonth.Keys).Distinct().OrderBy(m => m).ToList();
        var toClear = allMonths.Where(ym => !plannedByMonth.ContainsKey(ym) || plannedByMonth[ym] <= 0).ToList();
        if (toClear.Count > 0)
            await _budgets.ClearPlannedForAccountAsync(accountId, toClear, ct);

        foreach (var (ym, amount) in plannedByMonth.Where(kv => kv.Value > 0))
            await _budgets.UpsertPlannedForAccountAsync(accountId, [ym], amount, ct);
    }
}
