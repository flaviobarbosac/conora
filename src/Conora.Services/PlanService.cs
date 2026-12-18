using Conora.Domain.Catalog;
using Conora.Domain.Entities;
using Conora.Domain.Enums;
using Conora.Domain.Exceptions;
using Conora.Domain.Ports;
using Conora.Domain.Services;
using Conora.Infrastructure.Billing;
using Conora.Repository.Interface;
using Conora.Services.Common;
using Conora.Services.Contracts;
using Microsoft.Extensions.Options;

namespace Conora.Services;

public sealed class PlanService
{
    private readonly IFinanceRepository _repo;
    private readonly IFamilyGroupRepository _family;
    private readonly ITenantContext _tenant;
    private readonly IAuditEventRepository _audits;
    private readonly IUnitOfWork _uow;
    private readonly ICorrelationContext _correlation;
    private readonly IHotmartCourseStore _hotmart;
    private readonly HotmartOptions _hotmartOptions;

    // Scoped service: the middleware and the write guards share one evaluation per request.
    private AccessSnapshot? _snapshot;

    public PlanService(
        IFinanceRepository repo,
        IFamilyGroupRepository family,
        ITenantContext tenant,
        IAuditEventRepository audits,
        IUnitOfWork uow,
        ICorrelationContext correlation,
        IHotmartCourseStore hotmart,
        IOptions<HotmartOptions> hotmartOptions)
    {
        _repo = repo;
        _family = family;
        _tenant = tenant;
        _audits = audits;
        _uow = uow;
        _correlation = correlation;
        _hotmart = hotmart;
        _hotmartOptions = hotmartOptions.Value;
    }

    public async Task<PlanResponse> GetAsync(CancellationToken ct)
        => ToResponse(await GetAccessAsync(ct), DateTime.UtcNow);

    /// <summary>Current access phase (trial, subscribed, grace, expired or blocked).</summary>
    public async Task<AccessSnapshot> GetAccessAsync(CancellationToken ct)
    {
        if (_snapshot is not null)
            return _snapshot;

        var self = _tenant.UsuarioId ?? throw new ForbiddenException("Usuário não autenticado.");
        var now = DateTime.UtcNow;
        var own = await _repo.FirstOrDefaultAsync<WorkspaceSubscription>(_ => true, ct, track: false);

        WorkspaceSubscription? covering = own is not null && own.IsWritable(now) ? own : null;
        var coveredByFamily = false;
        if (covering is null)
        {
            var (familyPlan, _) = await TryFamilyOwnerPlanAsync(self, now, ct);
            if (familyPlan is not null)
            {
                covering = familyPlan;
                coveredByFamily = true;
            }
        }
        covering ??= own;

        var user = await _family.FindUserByIdAsync(self, ct);
        var hotmart = await ReadHotmartAccessAsync(user?.Email, ct);
        var isTrainingStudent = hotmart.AccessEndsAt is not null || (user?.IsTrainingStudent ?? false);
        var trialOverride = user?.TrialEndsAtUtc ?? (isTrainingStudent ? hotmart.AccessEndsAt : null);
        var state = AccessPolicy.Evaluate(
            user?.CreatedAt ?? now,
            covering,
            now,
            isTrainingStudent,
            trialOverride,
            user?.ComplimentaryAccessIndefinite ?? false,
            user?.ComplimentaryAccessUntilUtc);

        DateTime? exportOnlyUntil = null;
        if (state.Phase != AccessPhase.Subscribed && hotmart.ExportUntilUtc is DateTime exportUntil)
        {
            isTrainingStudent = false;
            if (now < exportUntil)
                exportOnlyUntil = exportUntil;
            state = new AccessState(AccessPhase.Blocked, state.TrialEndsAt, exportUntil);
        }

        var everSubscribed = own is not null || covering is not null;
        var grantIndefinite = state.Phase == AccessPhase.Granted && (user?.ComplimentaryAccessIndefinite ?? false);
        _snapshot = new AccessSnapshot(
            state, covering, coveredByFamily, isTrainingStudent, everSubscribed, exportOnlyUntil, grantIndefinite);
        return _snapshot;
    }

    /// <summary>
    /// Active grant: trial ends 90 days after the 98-day unlock (purchase date plus 98 days).
    /// Revoked grant: two-day export window, then no product access unless a paid plan covers the account.
    /// </summary>
    private async Task<HotmartAccess> ReadHotmartAccessAsync(string? email, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(email) || _hotmartOptions.ProductId <= 0)
            return HotmartAccess.None;

        var rows = await _hotmart.ListByEmailAsync(email.Trim().ToLowerInvariant(), _hotmartOptions.ProductId, ct);
        var now = DateTime.UtcNow;
        var unlock = rows
            .Where(p => !p.IsRevoked)
            .Select(p => HotmartCoursePurchase.AccessAvailableAtUtc(p.AcquiredAt))
            .Where(at => at <= now)
            .OrderByDescending(at => at)
            .FirstOrDefault();
        if (unlock != default)
            return HotmartAccess.Active(unlock.AddDays(AccessPolicy.StudentTrialDays));

        var revoked = rows
            .Where(p => p.Approved && p.RevokedAt is not null)
            .OrderByDescending(p => p.RevokedAt)
            .FirstOrDefault();
        return revoked?.ExportUntilUtc is DateTime until
            ? HotmartAccess.Revoked(until)
            : HotmartAccess.None;
    }

    private sealed record HotmartAccess(DateTime? AccessEndsAt, DateTime? ExportUntilUtc)
    {
        public static readonly HotmartAccess None = new(null, null);

        public static HotmartAccess Active(DateTime accessEndsAt) => new(accessEndsAt, null);

        public static HotmartAccess Revoked(DateTime exportUntilUtc) => new(null, exportUntilUtc);
    }

    /// <summary>True when the workspace has the full product (tasting, console grant or paid plan).</summary>
    public async Task<bool> HasFullAccessAsync(CancellationToken ct)
    {
        var access = await GetAccessAsync(ct);
        return HasFullAccess(access);
    }

    public static bool HasFullAccess(AccessSnapshot access)
        => access.State.Phase is AccessPhase.Subscribed or AccessPhase.Trial or AccessPhase.Granted;

    /// <summary>
    /// Duo and Família seats follow the plan stored on the account.
    /// A console concession does not downgrade them to Individual. Trial still has no invites.
    /// </summary>
    /// <remarks>
    /// Família anual (<c>FamilyPlusYearly</c>) and Duo (<c>FamilyYearly</c> / <c>FamilyMonthly</c>)
    /// are stored the same way for a console grant and for a paid subscription. The grant also marks
    /// the account as an open-ended concession. That mark stays on the account. The invite check
    /// ignores it and uses the stored plan, so the members e-mail field and QR code stay available
    /// on both paths.
    /// </remarks>
    public static PlanTier FamilySeatTier(AccessPhase phase, PlanTier? subscribedTier)
        => phase is AccessPhase.Subscribed or AccessPhase.Granted
           && subscribedTier is PlanTier.Family or PlanTier.FamilyPlus
            ? subscribedTier.Value
            : PlanTier.Individual;

    /// <summary>Blocks writes only when the account is blocked. Free tier still writes limited data.</summary>
    public async Task EnsureWritableAsync(CancellationToken ct)
    {
        var access = await GetAccessAsync(ct);
        if (access.State.Phase == AccessPhase.Blocked)
            throw new PlanBlockedException();
        if (!access.State.IsWritable)
            throw new PlanReadOnlyException();
    }

    /// <summary>Paid modules (projects, patrimony, members, milestones): full access only.</summary>
    public async Task EnsureFullAccessAsync(CancellationToken ct)
    {
        await EnsureWritableAsync(ct);
        if (!await HasFullAccessAsync(ct))
            throw new PlanReadOnlyException(
                "Este recurso é liberado nos planos pagos. Assine para cadastrar e editar.");
    }

    /// <summary>Free tier may only launch against starter essentials + salary.</summary>
    public async Task EnsureCategoryWritableAsync(string? categoryCode, CancellationToken ct)
    {
        await EnsureWritableAsync(ct);
        if (await HasFullAccessAsync(ct))
            return;
        if (!FreeTierLimits.AllowsCategoryCode(categoryCode))
            throw new PlanReadOnlyException(
                "No Conora grátis você lança só em Salario bruto, Aluguel, Energia eletrica, Agua e esgoto e Escola. Assine para liberar as outras categorias.");
    }

    /// <summary>
    /// One more family seat. Without an active Duo or Família plan the limit is Individual (no invites).
    /// </summary>
    public async Task EnsureCanAddFamilyMemberAsync(int currentExtraMembers, CancellationToken ct)
    {
        await EnsureFullAccessAsync(ct);
        var access = await GetAccessAsync(ct);
        var tier = FamilySeatTier(access.State.Phase, access.Subscription?.Tier);
        var max = PlanCatalog.MaxExtraMembers(tier) ?? 0;
        if (currentExtraMembers >= max)
            throw new ValidationException("email", PlanCatalog.FamilySeatMessage(tier));
    }

    /// <summary>
    /// Activates or renews only when the store confirmed the purchase (token from Play / App Store webhook or stub).
    /// </summary>
    public async Task<PlanResponse> SubscribeAsync(SubscribeRequest request, CancellationToken ct)
    {
        if (!PlanCatalog.IsSellable(request.Plan))
            throw new ValidationException("plan", "Plano inválido.");
        if (string.IsNullOrWhiteSpace(request.StorePurchaseToken))
            throw new ValidationException(
                "store",
                "A assinatura só muda quando a Google Play ou a App Store confirmar a compra.");

        return await ApplyStorePlanAsync(request.Plan, request.StorePurchaseToken.Trim(), "client", ct);
    }

    /// <summary>
    /// Mirrors a store-validated subscription state (app confirmation or store notification) on the
    /// user's workspace subscription. Entitled extends access to the store expiry; not entitled ends
    /// the plan only when it is the same store subscription that is currently linked.
    /// </summary>
    public async Task<PlanResponse> ApplyStoreConfirmationAsync(StorePurchaseConfirmation confirmation, CancellationToken ct)
    {
        if (!PlanCatalog.IsSellable(confirmation.Plan))
            throw new ValidationException("plan", "Plano inválido.");
        if (string.IsNullOrWhiteSpace(confirmation.StoreSubscriptionId))
            throw new ValidationException("store", "Token da loja obrigatório.");

        _tenant.Set(confirmation.UsuarioId);
        var now = DateTime.UtcNow;
        var storeId = confirmation.StoreSubscriptionId.Trim();
        var sub = await _repo.FirstOrDefaultAsync<WorkspaceSubscription>(_ => true, ct);
        string action;
        if (confirmation.Entitled)
        {
            // Without a store expiry (should not happen with live validation) grant one billing period.
            var expiresAt = confirmation.ExpiresAt
                ?? (PlanCatalog.IsYearly(confirmation.Plan) ? now.AddYears(1) : now.AddMonths(1));
            if (sub is null)
            {
                sub = WorkspaceSubscription.FromStore(confirmation.Plan, expiresAt, confirmation.Store, confirmation.ProductId, storeId);
                _repo.Add(sub);
            }
            else
            {
                sub.ApplyStorePeriod(confirmation.Plan, expiresAt, confirmation.Store, confirmation.ProductId, storeId);
            }
            action = "PlanSubscribedFromStore";
        }
        else
        {
            if (sub is null
                || !string.Equals(sub.Store, confirmation.Store, StringComparison.Ordinal)
                || !string.Equals(sub.StoreSubscriptionId, storeId, StringComparison.Ordinal))
            {
                // A late notice about a store subscription this account no longer uses must not touch the plan.
                _snapshot = null;
                return await GetAsync(ct);
            }
            sub.EndFromStore(confirmation.ExpiresAt is DateTime ended && ended < now ? ended : now);
            action = "PlanEndedFromStore";
        }

        AuditRecorder.Record(
            _audits,
            _correlation,
            "WorkspaceSubscription",
            sub.Id,
            action,
            new { confirmation.Plan, confirmation.Store, confirmation.ProductId, storeSubscriptionId = storeId, sub.ExpiresAt });
        await _uow.SaveChangesAsync(ct);

        _snapshot = null;
        return await GetAsync(ct);
    }

    private async Task<PlanResponse> ApplyStorePlanAsync(PlanKind plan, string purchaseToken, string store, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var sub = await _repo.FirstOrDefaultAsync<WorkspaceSubscription>(_ => true, ct);
        if (sub is null)
        {
            sub = WorkspaceSubscription.Activate(plan, now);
            _repo.Add(sub);
        }
        else
        {
            sub.Renew(plan, now);
        }

        AuditRecorder.Record(
            _audits,
            _correlation,
            "WorkspaceSubscription",
            sub.Id,
            "PlanSubscribedFromStore",
            new { plan, store, purchaseToken, sub.ExpiresAt });
        await _uow.SaveChangesAsync(ct);

        _snapshot = null;
        return await GetAsync(ct);
    }

    /// <returns>Covering family plan when writable; inGroupAsNonOwner true when the user is a member under another budget owner.</returns>
    private async Task<(WorkspaceSubscription? Plan, bool InGroupAsNonOwner)> TryFamilyOwnerPlanAsync(
        Guid self, DateTime now, CancellationToken ct)
    {
        var membership = await _family.FindActiveMembershipAsync(self, ct);
        if (membership is null)
            return (null, false);
        var group = await _family.GetGroupAsync(membership.FamilyGroupId, ct, track: false);
        if (group is null || group.BudgetOwnerUsuarioId == self)
            return (null, false);
        var ownerPlan = await _family.FindSubscriptionAsync(group.BudgetOwnerUsuarioId, ct);
        if (ownerPlan is not null && ownerPlan.IsWritable(now) && ownerPlan.Tier != PlanTier.Individual)
            return (ownerPlan, true);
        return (null, true);
    }

    private static PlanResponse ToResponse(AccessSnapshot access, DateTime now)
    {
        var sub = access.Subscription;
        var phase = access.State.Phase;
        var daysLeft = phase switch
        {
            AccessPhase.Trial => AccessPolicy.DaysUntil(access.State.TrialEndsAt, now),
            AccessPhase.Granted when !access.GrantIndefinite => AccessPolicy.DaysUntil(access.State.TrialEndsAt, now),
            AccessPhase.Grace => AccessPolicy.DaysUntil(access.State.BlockAt, now),
            AccessPhase.Subscribed when sub is not null => AccessPolicy.DaysUntil(sub.ExpiresAt, now),
            _ => 0
        };
        var offers = PlanCatalog.Offers
            .Select(o => new PlanOfferResponse(o.Kind, o.Tier, o.Yearly, o.Price, o.MonthlyEquivalent, PlanCatalog.MaxExtraMembers(o.Tier)))
            .ToList();

        var full = HasFullAccess(access);
        var planLabel = sub is null ? null : PlanCatalog.DisplayLabel(sub.Plan);
        return new PlanResponse(
            sub?.Plan,
            sub is null ? null : PlanCatalog.TierOf(sub.Plan),
            sub is not null && PlanCatalog.IsYearly(sub.Plan),
            sub?.EffectiveStatus(now) ?? SubscriptionStatus.Active,
            sub?.ExpiresAt,
            !full,
            sub is null ? null : WorkspaceSubscription.PriceOf(sub.Plan),
            phase,
            access.State.TrialEndsAt,
            access.State.BlockAt,
            daysLeft,
            access.CoveredByFamily,
            offers,
            access.IsTrainingStudent,
            full,
            access.EverSubscribed,
            planLabel,
            access.ExportOnlyUntil,
            access.GrantIndefinite);
    }
}

public sealed record AccessSnapshot(
    AccessState State,
    WorkspaceSubscription? Subscription,
    bool CoveredByFamily,
    bool IsTrainingStudent,
    bool EverSubscribed,
    DateTime? ExportOnlyUntil = null,
    bool GrantIndefinite = false);
