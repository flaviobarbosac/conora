using Conora.Domain.Entities;
using Conora.Domain.Ports;
using Conora.Infrastructure.Email;
using Conora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Conora.Services;

/// <summary>
/// Sends the six usage lessons. People already in Conora get them back to back.
/// People who enter from now on get one per day, starting the day after they arrive.
/// </summary>
public sealed class UsageEmailService
{
    private const int BatchSize = 30;

    private readonly AppDbContext _db;
    private readonly IEmailSender _email;
    private readonly IConfiguration _config;
    private readonly ILogger<UsageEmailService> _logger;

    public UsageEmailService(
        AppDbContext db,
        IEmailSender email,
        IConfiguration config,
        ILogger<UsageEmailService> logger)
    {
        _db = db;
        _email = email;
        _config = config;
        _logger = logger;
    }

    public async Task<int> SendDueAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var users = await _db.Users.IgnoreQueryFilters()
            .Where(user => user.DeletedAt == null
                && user.EmailsEnabled
                && user.UsageEmailStep < ConoraEmailCatalog.LessonCount)
            .OrderByDescending(user => user.UsageEmailCatchUp)
            .ThenBy(user => user.CreatedAt)
            .Take(BatchSize)
            .ToListAsync(ct);

        var sent = 0;
        foreach (var user in users)
        {
            if (user.UsageEmailCatchUp)
            {
                while (user.UsageEmailStep < ConoraEmailCatalog.LessonCount)
                {
                    if (!await TrySendAsync(user, now, ct))
                        break;
                    sent++;
                }
            }
            else if (UsageEmailPace.IsDue(user.CreatedAt, user.UsageEmailSentAt, now))
            {
                if (await TrySendAsync(user, now, ct))
                    sent++;
            }
        }

        return sent;
    }

    private async Task<bool> TrySendAsync(User user, DateTime now, CancellationToken ct)
    {
        var step = user.UsageEmailStep + 1;
        var message = ConoraEmailCatalog.Lesson(step, EmailLayoutFactory.PublicWebBase(_config));
        try
        {
            await _email.SendAsync(user.Email, message.Subject, message.Content, ct);
            user.MarkUsageEmailSent(now);
            await _db.SaveChangesAsync(ct);
            return true;
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("supressão", StringComparison.OrdinalIgnoreCase))
        {
            user.SkipUsageEmails();
            await _db.SaveChangesAsync(ct);
            _logger.LogWarning("Série de uso interrompida por supressão. Email={Email}", user.Email);
            return false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "E-mail de uso {Step} falhou para {Email}.", step, user.Email);
            return false;
        }
    }
}
