using Conora.Domain.Catalog;
using Conora.Domain.Ports;
using Conora.Infrastructure.Persistence;
using Conora.Services.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Conora.Services;

/// <summary>
/// Celebrates newly granted milestones: one push + one e-mail per person, covering every pending milestone.
/// WhatsApp is not used (proactive messages go push/e-mail only).
/// Delivery is at-most-once: the notice is marked and saved before sending, so a crash never repeats it
/// and a provider outage loses it (logged) instead of retrying.
/// </summary>
public sealed class MilestoneNoticeService
{
    private readonly AppDbContext _db;
    private readonly IEmailSender _email;
    private readonly PushNotificationService _push;
    private readonly IConfiguration _config;
    private readonly ILogger<MilestoneNoticeService> _logger;

    public MilestoneNoticeService(
        AppDbContext db,
        IEmailSender email,
        PushNotificationService push,
        IConfiguration config,
        ILogger<MilestoneNoticeService> logger)
    {
        _db = db;
        _email = email;
        _push = push;
        _config = config;
        _logger = logger;
    }

    /// <summary>Sends pending notices when inside the Brazil send window. Returns how many people were told.</summary>
    public async Task<int> SendDueAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        if (!MilestoneNoticeCopy.InSendWindow(BillsDueTodayCopy.BrazilLocal(now)))
            return 0;

        var pending = await _db.UserMilestones.IgnoreQueryFilters()
            .Where(milestone => milestone.DeletedAt == null && milestone.NotifiedAtUtc == null)
            .ToListAsync(ct);
        if (pending.Count == 0)
            return 0;

        var userIds = pending.Select(milestone => milestone.UsuarioId).Distinct().ToList();
        var users = await _db.Users.IgnoreQueryFilters()
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, ct);

        var link = $"{PublicWebBase()}/app/marcos";
        var told = 0;

        foreach (var group in pending.GroupBy(milestone => milestone.UsuarioId))
        {
            var milestones = group.ToList();
            if (!users.TryGetValue(group.Key, out var user) || user.DeletedAt is not null)
            {
                // Nobody to tell: close the notice so it never fires later.
                milestones.ForEach(milestone => milestone.MarkNotified(now));
                continue;
            }

            var highest = milestones
                .Select(milestone => MilestoneCatalog.ByKey(milestone.Key))
                .Where(definition => definition is not null)
                .OrderByDescending(definition => definition!.Age)
                .FirstOrDefault();
            if (highest is null)
            {
                milestones.ForEach(milestone => milestone.MarkNotified(now));
                continue;
            }

            milestones.ForEach(milestone => milestone.MarkNotified(now));
            await _db.SaveChangesAsync(ct);

            await TryEmailAsync(user.Id, user.Email, user.Name, user.EmailsEnabled, highest, milestones.Count, link, ct);
            if (user.PushNewsEnabled)
                await TryPushAsync(user.Id, highest, milestones.Count, ct);
            told++;
        }

        await _db.SaveChangesAsync(ct);
        return told;
    }

    private async Task TryEmailAsync(
        Guid userId,
        string email,
        string name,
        bool enabled,
        MilestoneDefinition highest,
        int count,
        string link,
        CancellationToken ct)
    {
        if (!enabled || string.IsNullOrWhiteSpace(email))
            return;
        try
        {
            var notice = ConoraEmailCatalog.MilestoneAchieved(name, highest, count, link);
            await _email.SendAsync(email, notice.Subject, notice.Content, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Milestone e-mail failed for {UserId}.", userId);
        }
    }

    private async Task TryPushAsync(Guid userId, MilestoneDefinition highest, int count, CancellationToken ct)
    {
        try
        {
            await _push.SendAsync(
                new SendPushRequest(
                    MilestoneNoticeCopy.PushTitle(highest, count),
                    MilestoneNoticeCopy.PushBody(highest, count),
                    new Dictionary<string, string>
                    {
                        ["type"] = "milestone_granted",
                        ["route"] = MilestoneNoticeCopy.Route,
                        ["key"] = highest.Key
                    },
                    [userId]),
                ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Milestone push failed for {UserId}.", userId);
        }
    }

    private string PublicWebBase()
    {
        var configured = _config["App:PublicWebUrl"];
        if (!string.IsNullOrWhiteSpace(configured))
            return configured.TrimEnd('/');
        var cors = _config["Cors:Origins:0"];
        if (!string.IsNullOrWhiteSpace(cors))
            return cors.TrimEnd('/');
        return "https://conora.com.br";
    }
}
