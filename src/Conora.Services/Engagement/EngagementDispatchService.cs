using Conora.Domain.Entities;
using Conora.Domain.Enums;
using EntryType = Conora.Domain.Enums.EntryType;
using Conora.Domain.Ports;
using Conora.Domain.Services;
using Conora.Repository.Interface;
using Conora.Services.Contracts;
using Microsoft.Extensions.Logging;

namespace Conora.Services.Engagement;

public sealed record EngagementSendRequest(
    EngagementKind Kind,
    string Title,
    string Body,
    string VariantKey,
    IReadOnlyDictionary<string, string>? Data = null,
    string? JourneyStep = null,
    bool AllowWhenOpenedToday = false,
    bool BypassDailyCap = false,
    bool PreferActions = false);

/// <summary>Single gate for habit and product engagement pushes.</summary>
public sealed class EngagementDispatchService
{
    public const int SendFromHour = 8;
    public const int SendUntilHour = 21;
    public const int MaxPerDay = 2;
    public const int MaxPerWeek = 10;
    public const int MinHoursBetween = 3;
    public const int IgnoredStreakLimit = 3;
    public const int ReducedWeeklyCap = 2;
    public const int InactiveOnlyAfterDays = 14;
    public const int StopAfterInactiveDays = 30;

    private readonly IFinanceRepository _repo;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;
    private readonly ITenantContext _tenant;
    private readonly PushNotificationService _push;
    private readonly ILogger<EngagementDispatchService> _logger;

    public EngagementDispatchService(
        IFinanceRepository repo,
        IUserRepository users,
        IUnitOfWork uow,
        ITenantContext tenant,
        PushNotificationService push,
        ILogger<EngagementDispatchService> logger)
    {
        _repo = repo;
        _users = users;
        _uow = uow;
        _tenant = tenant;
        _push = push;
        _logger = logger;
    }

    public async Task<bool> TrySendAsync(EngagementSendRequest request, CancellationToken ct, DateTime? utcNow = null)
    {
        if (_tenant.UsuarioId is not Guid userId)
            throw new InvalidOperationException("Tenant is required.");

        var now = utcNow ?? DateTime.UtcNow;
        var user = await _users.FindActiveByIdAsync(userId, ct);
        if (user is null)
            return false;

        var local = UserTimeZone.ToLocal(now, user.TimeZoneId);
        if (local.Hour < SendFromHour || local.Hour >= SendUntilHour)
            return false;

        if (!PreferenceAllows(user, request.Kind))
            return false;

        var tokens = await _repo.ListAsync<DevicePushToken>(null, ct, track: false);
        if (tokens.Count == 0)
            return false;

        var weekAgo = now.AddDays(-7);
        var recent = await _repo.ListAsync<EngagementDispatch>(
            d => d.SentAtUtc >= weekAgo && d.Channel == "push",
            ct,
            track: false);

        if (!request.BypassDailyCap)
        {
            var dayKey = UserTimeZone.LocalDateKey(now, user.TimeZoneId);
            var todayCount = recent.Count(d => UserTimeZone.LocalDateKey(d.SentAtUtc, user.TimeZoneId) == dayKey
                && CountsTowardCap(d.Kind));
            if (todayCount >= MaxPerDay)
                return false;

            var last = recent
                .Where(d => CountsTowardCap(d.Kind))
                .OrderByDescending(d => d.SentAtUtc)
                .FirstOrDefault();
            if (last is not null && (now - last.SentAtUtc) < TimeSpan.FromHours(MinHoursBetween))
                return false;

            var weeklyCap = IgnoredStreak(recent) >= IgnoredStreakLimit ? ReducedWeeklyCap : MaxPerWeek;
            if (recent.Count(d => CountsTowardCap(d.Kind)) >= weeklyCap)
                return false;
        }

        if (recent.Any(d => d.Kind == request.Kind
            && UserTimeZone.LocalDateKey(d.SentAtUtc, user.TimeZoneId) == UserTimeZone.LocalDateKey(now, user.TimeZoneId)
            && (request.JourneyStep is null || d.JourneyStep == request.JourneyStep)))
            return false;

        var daysAway = DaysSinceOpen(user, now);
        if (daysAway >= StopAfterInactiveDays
            && request.Kind != EngagementKind.Reengagement)
            return false;

        if (daysAway >= InactiveOnlyAfterDays
            && request.Kind is not (EngagementKind.Reengagement or EngagementKind.TrialConversion or EngagementKind.Milestone))
            return false;

        if (!request.AllowWhenOpenedToday && OpenedOrLaunchedToday(user, now, await HasEntryTodayAsync(user, now, ct), await HasZeroTodayAsync(user, now, ct)))
        {
            if (request.Kind is not EngagementKind.BudgetAttention and not EngagementKind.DailySnooze)
                return false;
        }

        var data = request.Data is null
            ? new Dictionary<string, string>()
            : new Dictionary<string, string>(request.Data);
        data["type"] = request.Kind.ToString();
        data["variant"] = request.VariantKey;
        if (request.JourneyStep is not null)
            data["journeyStep"] = request.JourneyStep;
        if (request.PreferActions && !data.ContainsKey("actions"))
            data["actions"] = "daily_reminder";

        try
        {
            await _push.SendAsync(
                new SendPushRequest(request.Title, request.Body, data, [userId]),
                ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Engagement push failed for {UserId} kind {Kind}", userId, request.Kind);
            return false;
        }

        _repo.Add(EngagementDispatch.Record(request.Kind, request.VariantKey, now, "push", request.JourneyStep));
        await _uow.SaveChangesAsync(ct);
        return true;
    }

    public async Task RecordEmailAsync(
        EngagementKind kind,
        string variantKey,
        string? journeyStep,
        CancellationToken ct,
        DateTime? utcNow = null)
    {
        var now = utcNow ?? DateTime.UtcNow;
        _repo.Add(EngagementDispatch.Record(kind, variantKey, now, "email", journeyStep));
        await _uow.SaveChangesAsync(ct);
    }

    public static bool CountsTowardCap(EngagementKind kind)
        => kind is not (EngagementKind.Milestone);

    public static bool PreferenceAllows(User user, EngagementKind kind) => kind switch
    {
        EngagementKind.DailyReminder or EngagementKind.DailySnooze or EngagementKind.StreakCelebrate
            or EngagementKind.StreakAtRisk => user.PushDailyReminderEnabled,
        EngagementKind.WeeklySummary or EngagementKind.MonthCloseInvite or EngagementKind.MonthClosed
            => user.PushSummariesEnabled,
        EngagementKind.Journey => user.PushTipsEnabled,
        EngagementKind.Milestone => user.PushNewsEnabled,
        EngagementKind.BillDueSoon or EngagementKind.BudgetAttention or EngagementKind.FamilyActivity
            or EngagementKind.TrialConversion or EngagementKind.Reengagement => true,
        _ => true
    };

    public static int IgnoredStreak(IReadOnlyList<EngagementDispatch> recent)
    {
        var ordered = recent
            .Where(d => CountsTowardCap(d.Kind) && d.Channel == "push")
            .OrderByDescending(d => d.SentAtUtc)
            .ToList();
        var streak = 0;
        foreach (var item in ordered)
        {
            if (item.ActionAtUtc is not null)
                break;
            streak++;
        }

        return streak;
    }

    public static int DaysSinceOpen(User user, DateTime utcNow)
    {
        var last = user.LastOpenedAtUtc ?? user.CreatedAt;
        return Math.Max(0, (int)(utcNow.Date - last.Date).TotalDays);
    }

    public static bool OpenedOrLaunchedToday(User user, DateTime utcNow, bool hasEntry, bool hasZero)
    {
        var day = UserTimeZone.LocalDateKey(utcNow, user.TimeZoneId);
        if (hasEntry || hasZero)
            return true;
        if (user.LastOpenedAtUtc is DateTime opened
            && UserTimeZone.LocalDateKey(opened, user.TimeZoneId) == day)
            return true;
        return false;
    }

    private async Task<bool> HasEntryTodayAsync(User user, DateTime utcNow, CancellationToken ct)
    {
        var local = UserTimeZone.ToLocal(utcNow, user.TimeZoneId);
        var dayStart = DateTime.SpecifyKind(local.Date, DateTimeKind.Unspecified);
        var zone = UserTimeZone.Resolve(user.TimeZoneId);
        var startUtc = TimeZoneInfo.ConvertTimeToUtc(dayStart, zone);
        var endUtc = startUtc.AddDays(1);
        var from = user.RestartFromUtc ?? DateTime.MinValue;
        return await _repo.AnyAsync<Entry>(
            e => e.OccurredAt >= startUtc && e.OccurredAt < endUtc && e.OccurredAt >= from
                 && (e.Type == EntryType.Expense || e.Type == EntryType.Income || e.Type == EntryType.Contribution),
            ct);
    }

    private async Task<bool> HasZeroTodayAsync(User user, DateTime utcNow, CancellationToken ct)
    {
        var day = UserTimeZone.LocalDateKey(utcNow, user.TimeZoneId);
        return await _repo.AnyAsync<DayZeroMark>(m => m.LocalDate == day, ct);
    }
}
