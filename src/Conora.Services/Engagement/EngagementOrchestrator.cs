using Conora.Domain.Catalog;
using Conora.Domain.Entities;
using Conora.Domain.Enums;
using PlanKind = Conora.Domain.Enums.PlanKind;
using Conora.Domain.Ports;
using Conora.Domain.Services;
using Conora.Repository.Interface;
using Conora.Services.Contracts;
using EmailContent = Conora.Domain.Ports.EmailContent;
using Microsoft.Extensions.Logging;

namespace Conora.Services.Engagement;

/// <summary>Picks the highest-priority engagement for the current user on each worker tick.</summary>
public sealed class EngagementOrchestrator
{
    private readonly IFinanceRepository _repo;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;
    private readonly ITenantContext _tenant;
    private readonly EngagementDispatchService _gate;
    private readonly FamilyGroupService _family;
    private readonly IFamilyGroupRepository _familyRepo;
    private readonly BudgetService _budgets;
    private readonly BudgetAttentionNotifier _attention;
    private readonly PlanService _plan;
    private readonly IEmailSender _email;
    private readonly ILogger<EngagementOrchestrator> _logger;

    public EngagementOrchestrator(
        IFinanceRepository repo,
        IUserRepository users,
        IUnitOfWork uow,
        ITenantContext tenant,
        EngagementDispatchService gate,
        FamilyGroupService family,
        IFamilyGroupRepository familyRepo,
        BudgetService budgets,
        BudgetAttentionNotifier attention,
        PlanService plan,
        IEmailSender email,
        ILogger<EngagementOrchestrator> logger)
    {
        _repo = repo;
        _users = users;
        _uow = uow;
        _tenant = tenant;
        _gate = gate;
        _family = family;
        _familyRepo = familyRepo;
        _budgets = budgets;
        _attention = attention;
        _plan = plan;
        _email = email;
        _logger = logger;
    }

    public async Task<bool> RunForCurrentUserAsync(CancellationToken ct, DateTime? utcNow = null)
    {
        if (_tenant.UsuarioId is not Guid userId)
            return false;

        var now = utcNow ?? DateTime.UtcNow;
        var user = await _users.FindActiveByIdAsync(userId, ct);
        if (user is null)
            return false;

        var local = UserTimeZone.ToLocal(now, user.TimeZoneId);
        var dayKey = UserTimeZone.LocalDateKey(now, user.TimeZoneId);
        var name = EngagementCopy.FirstName(user.Name);
        var daysSinceSignup = Math.Max(0, (local.Date - UserTimeZone.ToLocal(user.CreatedAt, user.TimeZoneId).Date).Days);
        var daysAway = EngagementDispatchService.DaysSinceOpen(user, now);

        if (daysAway >= EngagementDispatchService.StopAfterInactiveDays)
        {
            if (await TryReengagementAsync(user, name, daysAway, now, ct))
                return true;
            return false;
        }

        if (await TryTrialConversionAsync(user, name, daysSinceSignup, now, ct))
            return true;

        if (await TryBudgetAttentionRetryAsync(user, local, now, ct))
            return true;

        if (await TryDailyReminderAsync(user, name, local, dayKey, now, ct))
            return true;

        if (await TrySnoozeAsync(user, name, local, dayKey, now, ct))
            return true;

        if (await TryStreakAtRiskAsync(user, name, local, dayKey, now, ct))
            return true;

        if (await TryWeeklySummaryAsync(user, local, now, ct))
            return true;

        if (await TryMonthCloseInviteAsync(user, local, now, ct))
            return true;

        if (await TryJourneyAsync(user, name, daysSinceSignup, local, now, ct))
            return true;

        if (await TryStreakCelebrateAsync(user, name, dayKey, now, ct))
            return true;

        if (daysAway >= 3 && await TryReengagementAsync(user, name, daysAway, now, ct))
            return true;

        return false;
    }

    private async Task<bool> TryDailyReminderAsync(
        User user, string name, DateTime local, string dayKey, DateTime now, CancellationToken ct)
    {
        if (!user.PushDailyReminderEnabled)
            return false;
        if (local.Hour < user.DailyReminderHour)
            return false;
        if (await HasActivityTodayAsync(user, dayKey, now, ct))
            return false;

        var streak = await StreakDaysAsync(user, dayKey, ct);
        var used = await UsedVariantKeysAsync(EngagementKind.DailyReminder, now.AddDays(-14), ct);
        var (context, category, weekday) = await PreferredDailyContextAsync(user, local, streak, ct);
        var pick = EngagementCopy.Pick(EngagementCopy.DailyReminder, used, context);
        var title = EngagementCopy.Format(pick.Title, name, streak, category, weekday);
        var body = EngagementCopy.Format(pick.Body, name, streak, category, weekday);
        // Always attach native actions; snooze button is included only when reminder hour ≤ 18.
        var actions = user.DailyReminderHour <= 18 ? "daily_reminder" : "daily_reminder_nosnooze";

        return await _gate.TrySendAsync(
            new EngagementSendRequest(
                EngagementKind.DailyReminder,
                title,
                body,
                pick.Key,
                new Dictionary<string, string>
                {
                    ["route"] = "/lancamentos/novo",
                    ["actions"] = actions
                },
                PreferActions: true),
            ct,
            now);
    }

    private async Task<bool> TrySnoozeAsync(
        User user, string name, DateTime local, string dayKey, DateTime now, CancellationToken ct)
    {
        if (user.DailyReminderSnoozeUntilUtc is not DateTime until || until > now)
            return false;
        if (local.Hour < 21)
            return false;
        if (await HasActivityTodayAsync(user, dayKey, now, ct))
        {
            user.ClearDailyReminderSnooze();
            await _uow.SaveChangesAsync(ct);
            return false;
        }

        var sent = await _gate.TrySendAsync(
            new EngagementSendRequest(
                EngagementKind.DailySnooze,
                "Lembrete",
                $"{name}, ainda dá tempo de lançar o dia de hoje.",
                "snooze_21",
                new Dictionary<string, string> { ["route"] = "/lancamentos/novo" },
                AllowWhenOpenedToday: false),
            ct,
            now);
        user.ClearDailyReminderSnooze();
        await _uow.SaveChangesAsync(ct);
        return sent;
    }

    private async Task<bool> TryStreakAtRiskAsync(
        User user, string name, DateTime local, string dayKey, DateTime now, CancellationToken ct)
    {
        if (local.Hour < 20)
            return false;
        if (await HasActivityTodayAsync(user, dayKey, now, ct))
            return false;
        var streak = await StreakDaysAsync(user, dayKey, ct);
        if (streak < 5)
            return false;

        return await _gate.TrySendAsync(
            new EngagementSendRequest(
                EngagementKind.StreakAtRisk,
                "Sequência em risco",
                $"Sua sequência de {streak} dias termina hoje se nada for lançado. Foi um dia sem gastos?",
                "streak_risk",
                new Dictionary<string, string> { ["route"] = "/lancamentos/novo" }),
            ct,
            now);
    }

    private async Task<bool> TryStreakCelebrateAsync(User user, string name, string dayKey, DateTime now, CancellationToken ct)
    {
        if (!await HasActivityTodayAsync(user, dayKey, now, ct))
            return false;
        var streak = await StreakDaysAsync(user, dayKey, ct);
        if (streak is not (3 or 7 or 15 or 30))
            return false;

        return await _gate.TrySendAsync(
            new EngagementSendRequest(
                EngagementKind.StreakCelebrate,
                $"{streak} dias seguidos",
                $"{streak} dias seguidos lançando! Agora você sabe pra onde vai cada real.",
                $"streak_{streak}",
                new Dictionary<string, string> { ["route"] = "/lancamentos/novo" },
                AllowWhenOpenedToday: true),
            ct,
            now);
    }

    private async Task<bool> TryWeeklySummaryAsync(User user, DateTime local, DateTime now, CancellationToken ct)
    {
        if (!user.PushSummariesEnabled)
            return false;
        if (local.DayOfWeek != DayOfWeek.Sunday || local.Hour < 10)
            return false;

        var weekStart = local.Date.AddDays(-6);
        var zone = UserTimeZone.Resolve(user.TimeZoneId);
        var startUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(weekStart, DateTimeKind.Unspecified), zone);
        var endUtc = startUtc.AddDays(7);
        var from = user.RestartFromUtc ?? DateTime.MinValue;
        var has = await _repo.AnyAsync<Entry>(
            e => e.OccurredAt >= startUtc && e.OccurredAt < endUtc && e.OccurredAt >= from
                 && e.Type == EntryType.Expense,
            ct);
        if (!has)
            return false;

        return await _gate.TrySendAsync(
            new EngagementSendRequest(
                EngagementKind.WeeklySummary,
                "Resumo da semana",
                "Sua semana está pronta no Raio-X da Vida Financeira. Quer ver o que mudou?",
                "weekly_summary",
                new Dictionary<string, string> { ["route"] = "/raio-x" }),
            ct,
            now);
    }

    private async Task<bool> TryMonthCloseInviteAsync(User user, DateTime local, DateTime now, CancellationToken ct)
    {
        if (!user.PushSummariesEnabled)
            return false;
        if (local.Day != 1 || local.Hour < 10)
            return false;

        return await _gate.TrySendAsync(
            new EngagementSendRequest(
                EngagementKind.MonthCloseInvite,
                "Fechou o mês",
                "O mês anterior fechou. Quer ver o Raio-X da Vida Financeira?",
                "month_day1",
                new Dictionary<string, string> { ["route"] = "/raio-x" }),
            ct,
            now);
    }

    private async Task<bool> TryJourneyAsync(
        User user, string name, int daysSinceSignup, DateTime local, DateTime now, CancellationToken ct)
    {
        if (!user.PushTipsEnabled)
            return false;
        if (daysSinceSignup > 30)
            return false;

        var step = JourneyStepFor(daysSinceSignup, local, user);
        if (step is null)
            return false;
        if (!await JourneyStillNeededAsync(user, step, ct))
            return false;

        // D0: 2h after signup, inside window
        if (step == "D0")
        {
            var localCreated = UserTimeZone.ToLocal(user.CreatedAt, user.TimeZoneId);
            if (local < localCreated.AddHours(2))
                return false;
        }
        else if (local.Hour < 18)
        {
            return false;
        }

        var copy = EngagementCopy.Journey(step, name);
        var hasToken = await _repo.AnyAsync<DevicePushToken>(_ => true, ct);
        if (hasToken)
        {
            return await _gate.TrySendAsync(
                new EngagementSendRequest(
                    EngagementKind.Journey,
                    copy.Title,
                    copy.Body,
                    copy.Key,
                    new Dictionary<string, string> { ["route"] = EngagementCopy.JourneyRoute(step) },
                    JourneyStep: step),
                ct,
                now);
        }

        if (!user.EmailsEnabled)
            return false;

        try
        {
            var link = "https://conora.com.br/app" + EngagementCopy.JourneyRoute(step);
            await _email.SendAsync(
                user.Email,
                copy.Title,
                new EmailContent(copy.Title, [copy.Body])
                {
                    ActionLabel = "Abrir no Conora",
                    ActionUrl = link
                },
                ct);
            await _gate.RecordEmailAsync(EngagementKind.Journey, copy.Key, step, ct, now);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Journey e-mail failed for {UserId} step {Step}", user.Id, step);
            return false;
        }
    }

    private async Task<bool> TryTrialConversionAsync(User user, string name, int daysSinceSignup, DateTime now, CancellationToken ct)
    {
        var state = AccessPolicy.Evaluate(
            user.CreatedAt,
            null,
            now,
            user.IsTrainingStudent,
            user.TrialEndsAtUtc,
            user.ComplimentaryAccessIndefinite,
            user.ComplimentaryAccessUntilUtc);

        if (state.Phase == AccessPhase.Subscribed)
            return false;

        var priceIndividual = PlanCatalog.PriceOf(PlanKind.IndividualMonthly).ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        var priceDuo = PlanCatalog.PriceOf(PlanKind.FamilyMonthly).ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));

        string? milestone = null;
        if (state.Phase == AccessPhase.Trial)
        {
            milestone = daysSinceSignup switch
            {
                15 => "half",
                23 => "d23",
                27 => "d27",
                30 => "d30",
                _ => null
            };
        }
        else if (state.Phase is AccessPhase.Grace or AccessPhase.Blocked or AccessPhase.Expired)
        {
            var daysAfter = Math.Max(0, (int)(now - state.TrialEndsAt).TotalDays);
            milestone = daysAfter switch
            {
                1 => "after1",
                7 => "after7",
                _ => null
            };

            // After trial: at most one conversion per week for 30 days
            if (milestone is not null)
            {
                var weekAgo = now.AddDays(-7);
                if (await _repo.AnyAsync<EngagementDispatch>(
                        d => d.Kind == EngagementKind.TrialConversion && d.SentAtUtc >= weekAgo, ct))
                    return false;
                if (daysAfter > 30)
                    return false;
            }
        }

        if (milestone is null)
            return false;

        var invited = (await _familyRepo.ListInvitesByInviterAsync(user.Id, ct)).Count > 0;
        var copy = EngagementCopy.TrialConversion(milestone, name, priceIndividual, priceDuo, mentionDuo: invited);
        return await _gate.TrySendAsync(
            new EngagementSendRequest(
                EngagementKind.TrialConversion,
                copy.Title,
                copy.Body,
                copy.Key,
                new Dictionary<string, string> { ["route"] = "/plano" },
                JourneyStep: milestone),
            ct,
            now);
    }

    private async Task<bool> TryReengagementAsync(User user, string name, int daysAway, DateTime now, CancellationToken ct)
    {
        var step = daysAway switch
        {
            >= 30 => 30,
            >= 14 => 14,
            >= 7 => 7,
            >= 3 => 3,
            _ => 0
        };
        if (step == 0)
            return false;

        if (await _repo.AnyAsync<EngagementDispatch>(
                d => d.Kind == EngagementKind.Reengagement && d.JourneyStep == $"away_{step}", ct))
            return false;

        var copy = EngagementCopy.Reengagement(step, name);
        var route = step == 7 ? "/configuracoes?recomeçar=1" : "/lancamentos/novo";
        return await _gate.TrySendAsync(
            new EngagementSendRequest(
                EngagementKind.Reengagement,
                copy.Title,
                copy.Body,
                copy.Key,
                new Dictionary<string, string> { ["route"] = route },
                JourneyStep: $"away_{step}",
                AllowWhenOpenedToday: false),
            ct,
            now);
    }

    private static string? JourneyStepFor(int daysSinceSignup, DateTime local, User user)
    {
        // Exact day match; past days are never recovered.
        return daysSinceSignup switch
        {
            0 => "D0",
            1 => "D1",
            3 => "D3",
            5 => "D5",
            8 => "D8",
            10 => "D10",
            14 => "D14",
            16 => "D16",
            18 => "D18",
            30 => "D30",
            _ => null
        };
    }

    private async Task<bool> JourneyStillNeededAsync(User user, string step, CancellationToken ct)
    {
        if (await _repo.AnyAsync<EngagementDispatch>(
                d => d.Kind == EngagementKind.Journey && d.JourneyStep == step, ct))
            return false;

        return step switch
        {
            "D0" => !await _repo.AnyAsync<Entry>(e => e.Type == EntryType.Expense, ct),
            "D1" => !await _repo.AnyAsync<Budget>(_ => true, ct),
            "D3" => !await _repo.AnyAsync<IncomeSource>(_ => true, ct),
            "D5" => !await _repo.AnyAsync<BudgetLine>(l => l.ExpenseDay != null, ct),
            "D8" => true,
            "D10" => user.PriorTrackingAnswer is null,
            "D14" => await _repo.AnyAsync<Entry>(e => e.Type == EntryType.Expense, ct),
            "D16" => await NeedsFamilyInviteNudgeAsync(ct),
            "D18" => user.DailyReminderHour == 18,
            "D30" => true,
            _ => false
        };
    }

    /// <summary>D16 only when alone and the paid plan actually allows an invite (Duo/Família).</summary>
    private async Task<bool> NeedsFamilyInviteNudgeAsync(CancellationToken ct)
    {
        if ((await _family.GetReadableUsuarioIdsAsync(ct, SharingScope.Family)).Count > 1)
            return false;

        var access = await _plan.GetAccessAsync(ct);
        var tier = PlanService.FamilySeatTier(access.State.Phase, access.Subscription?.Tier);
        return (PlanCatalog.MaxExtraMembers(tier) ?? 0) > 0;
    }

    private async Task<bool> HasActivityTodayAsync(User user, string dayKey, DateTime now, CancellationToken ct)
    {
        if (await _repo.AnyAsync<DayZeroMark>(m => m.LocalDate == dayKey, ct))
            return true;

        var local = UserTimeZone.ToLocal(now, user.TimeZoneId);
        var zone = UserTimeZone.Resolve(user.TimeZoneId);
        var startUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local.Date, DateTimeKind.Unspecified), zone);
        var endUtc = startUtc.AddDays(1);
        var from = user.RestartFromUtc ?? DateTime.MinValue;
        return await _repo.AnyAsync<Entry>(
            e => e.OccurredAt >= startUtc && e.OccurredAt < endUtc && e.OccurredAt >= from
                 && (e.Type == EntryType.Expense || e.Type == EntryType.Income || e.Type == EntryType.Contribution),
            ct);
    }

    private async Task<int> StreakDaysAsync(User user, string todayKey, CancellationToken ct)
    {
        var today = DateOnly.ParseExact(todayKey, "yyyy-MM-dd");
        var from = user.RestartFromUtc is DateTime r
            ? DateOnly.FromDateTime(UserTimeZone.ToLocal(r, user.TimeZoneId))
            : today.AddDays(-120);

        var fromKey = from.ToString("yyyy-MM-dd");
        var zeros = await _repo.ListAsync<DayZeroMark>(null, ct, track: false);
        var zeroSet = zeros
            .Where(z => string.CompareOrdinal(z.LocalDate, fromKey) >= 0)
            .Select(z => z.LocalDate)
            .ToHashSet(StringComparer.Ordinal);

        var zone = UserTimeZone.Resolve(user.TimeZoneId);
        var startUtc = TimeZoneInfo.ConvertTimeToUtc(
            DateTime.SpecifyKind(from.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified), zone);
        var entries = await _repo.ListAsync<Entry>(
            e => e.OccurredAt >= startUtc
                 && (e.Type == EntryType.Expense || e.Type == EntryType.Income || e.Type == EntryType.Contribution),
            ct,
            track: false);
        var entryDays = entries
            .Select(e => UserTimeZone.LocalDateKey(e.OccurredAt, user.TimeZoneId))
            .ToHashSet(StringComparer.Ordinal);

        var streak = 0;
        for (var d = today; d >= from; d = d.AddDays(-1))
        {
            var key = d.ToString("yyyy-MM-dd");
            if (zeroSet.Contains(key) || entryDays.Contains(key))
                streak++;
            else
                break;
        }

        return streak;
    }

    private async Task<HashSet<string>> UsedVariantKeysAsync(EngagementKind kind, DateTime sinceUtc, CancellationToken ct)
    {
        var rows = await _repo.ListAsync<EngagementDispatch>(
            d => d.Kind == kind && d.SentAtUtc >= sinceUtc, ct, track: false);
        return rows.Select(r => r.VariantKey).ToHashSet(StringComparer.Ordinal);
    }

    private async Task<bool> TryBudgetAttentionRetryAsync(User user, DateTime local, DateTime now, CancellationToken ct)
    {
        var ym = Competence.From(local);
        var pending = await _repo.AnyAsync<AlertSeen>(
            s => s.CompetenceYm == ym && s.Code == BudgetAttentionCopy.PendingCode, ct);
        if (!pending)
            return false;

        var budget = await _budgets.GetAsync(ym, ct);
        return await _attention.RetryPendingAsync(budget, user.TimeZoneId, now, ct);
    }

    private async Task<(string? Context, string Category, string Weekday)> PreferredDailyContextAsync(
        User user, DateTime local, int streak, CancellationToken ct)
    {
        var weekday = local.ToString("dddd", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"));
        if (streak >= 5)
            return ("streak", "mercado", weekday);

        if (await IsPaydayAsync(local, ct))
            return ("payday", "mercado", weekday);

        var frequent = await FrequentCategoryOnWeekdayAsync(user, local, ct);
        if (frequent is not null)
            return ("frequent_category", frequent, weekday);

        if (local.DayOfWeek == DayOfWeek.Friday)
            return ("friday", "mercado", weekday);
        if (local.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            return ("weekend", "mercado", weekday);
        return (null, "mercado", weekday);
    }

    private async Task<bool> IsPaydayAsync(DateTime local, CancellationToken ct)
    {
        // Income budget lines with a due day matching today (salary / payday).
        var ym = Competence.From(local);
        var budget = (await _repo.ListAsync<Budget>(b => b.CompetenceYm == ym, ct, track: false)).FirstOrDefault();
        if (budget is null)
            return local.Day is 1 or 5 or 30;

        var lines = await _repo.ListAsync<BudgetLine>(
            l => l.BudgetId == budget.Id && l.ExpenseDay == local.Day, ct, track: false);
        if (lines.Count == 0)
            return local.Day is 1 or 5 or 30;

        var catIds = lines.Select(l => l.CategoryId).Distinct().ToList();
        return await _repo.AnyAsync<Category>(
            c => catIds.Contains(c.Id) && c.Section == CategorySection.Income, ct);
    }

    private async Task<string?> FrequentCategoryOnWeekdayAsync(User user, DateTime local, CancellationToken ct)
    {
        var zone = UserTimeZone.Resolve(user.TimeZoneId);
        var fromLocal = local.Date.AddDays(-56);
        var fromUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(fromLocal, DateTimeKind.Unspecified), zone);
        var from = user.RestartFromUtc is DateTime r && r > fromUtc ? r : fromUtc;
        var entries = await _repo.ListAsync<Entry>(
            e => e.OccurredAt >= from && e.Type == EntryType.Expense, ct, track: false);
        if (entries.Count == 0)
            return null;

        var sameWeekday = entries
            .Where(e => UserTimeZone.ToLocal(e.OccurredAt, user.TimeZoneId).DayOfWeek == local.DayOfWeek)
            .GroupBy(e => e.CategoryId)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault();
        if (sameWeekday is null || sameWeekday.Count() < 2)
            return null;

        var cat = await _repo.FirstOrDefaultAsync<Category>(c => c.Id == sameWeekday.Key, ct, track: false);
        var name = cat?.Name?.Trim();
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }
}
