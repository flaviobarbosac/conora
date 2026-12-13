using Conora.Domain.Entities;
using Conora.Domain.Enums;
using Conora.Domain.Exceptions;
using Conora.Domain.Ports;
using Conora.Domain.Services;
using Conora.Repository.Interface;
using Conora.Services.Contracts;

namespace Conora.Services.Engagement;

public sealed class EngagementUserService
{
    private readonly IFinanceRepository _repo;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;
    private readonly ITenantContext _tenant;

    public EngagementUserService(
        IFinanceRepository repo,
        IUserRepository users,
        IUnitOfWork uow,
        ITenantContext tenant)
    {
        _repo = repo;
        _users = users;
        _uow = uow;
        _tenant = tenant;
    }

    public async Task TouchOpenedAsync(TouchOpenedRequest request, CancellationToken ct)
    {
        var user = await RequireUserAsync(ct);
        user.TouchOpened(DateTime.UtcNow, request.TimeZoneId);
        await _uow.SaveChangesAsync(ct);
    }

    public async Task MarkPermissionExplainedAsync(CancellationToken ct)
    {
        var user = await RequireUserAsync(ct);
        user.MarkPushPermissionExplained();
        await _uow.SaveChangesAsync(ct);
    }

    public async Task MarkDayZeroAsync(CancellationToken ct)
    {
        var user = await RequireUserAsync(ct);
        var day = UserTimeZone.LocalDateKey(DateTime.UtcNow, user.TimeZoneId);
        if (await _repo.AnyAsync<DayZeroMark>(m => m.LocalDate == day, ct))
            return;

        _repo.Add(DayZeroMark.Mark(day, DateTime.UtcNow));
        await MarkLastDailyActionAsync("zero", ct);
        await _uow.SaveChangesAsync(ct);
    }

    public async Task SnoozeDailyReminderAsync(CancellationToken ct)
    {
        var user = await RequireUserAsync(ct);
        if (user.DailyReminderHour > 18)
            throw new ValidationException("dailyReminderHour", "Lembrar mais tarde só vale até as 18h.");

        var local = UserTimeZone.ToLocal(DateTime.UtcNow, user.TimeZoneId);
        var twentyOne = DateTime.SpecifyKind(local.Date.AddHours(21), DateTimeKind.Unspecified);
        var untilUtc = TimeZoneInfo.ConvertTimeToUtc(twentyOne, UserTimeZone.Resolve(user.TimeZoneId));
        user.SnoozeDailyReminderUntil(untilUtc);
        await MarkLastDailyActionAsync("snooze", ct);
        await _uow.SaveChangesAsync(ct);
    }

    public async Task RestartFromZeroAsync(CancellationToken ct)
    {
        var user = await RequireUserAsync(ct);
        user.RestartFromZero(DateTime.UtcNow);
        await _uow.SaveChangesAsync(ct);
    }

    public async Task SetPriorTrackingAsync(PriorTrackingRequest request, CancellationToken ct)
    {
        var user = await RequireUserAsync(ct);
        user.SetPriorTrackingAnswer(request.Answer);
        await _uow.SaveChangesAsync(ct);
    }

    private async Task MarkLastDailyActionAsync(string action, CancellationToken ct)
    {
        var recent = await _repo.ListAsync<EngagementDispatch>(
            d => d.Kind == EngagementKind.DailyReminder || d.Kind == EngagementKind.DailySnooze,
            ct,
            track: true);
        var last = recent.OrderByDescending(d => d.SentAtUtc).FirstOrDefault();
        last?.MarkAction(action, DateTime.UtcNow);
    }

    private async Task<User> RequireUserAsync(CancellationToken ct)
    {
        if (_tenant.UsuarioId is not Guid id)
            throw new UnauthorizedAccessException("Tenant não autenticado.");
        return await _users.FindActiveByIdAsync(id, ct)
            ?? throw new NotFoundException("User", id);
    }
}

public sealed record TouchOpenedRequest(string? TimeZoneId);
public sealed record PriorTrackingRequest(string Answer);
