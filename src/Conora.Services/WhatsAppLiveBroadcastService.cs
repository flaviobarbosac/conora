using System.Text.RegularExpressions;
using Conora.Domain.Entities;
using Conora.Domain.Exceptions;
using Conora.Domain.Ports;
using Conora.Infrastructure.Persistence;
using Conora.Services.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Conora.Services;

/// <summary>
/// Sends the four approved live templates. Skips anyone without the WhatsApp notice switch or a paired number.
/// </summary>
public sealed class WhatsAppLiveBroadcastService
{
    private static readonly Regex SuffixPattern = new("^[a-zA-Z0-9][a-zA-Z0-9/_-]*$", RegexOptions.CultureInvariant);

    private readonly AppDbContext _db;
    private readonly IWhatsAppMessenger _whatsApp;

    public WhatsAppLiveBroadcastService(AppDbContext db, IWhatsAppMessenger whatsApp)
    {
        _db = db;
        _whatsApp = whatsApp;
    }

    public async Task<LiveBroadcastResult> SendAsync(LiveBroadcastRequest request, CancellationToken ct)
    {
        if (!_whatsApp.IsConfigured)
            throw new ValidationException("whatsapp", "WhatsApp não configurado.");

        var template = (request.Template ?? "").Trim().ToLowerInvariant();
        var ids = (request.UserIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0)
            throw new ValidationException("userIds", "Escolha ao menos um tipo de plano.");

        var eventName = Clean(request.EventName);
        var whenDate = Clean(request.Date);
        var whenTime = Clean(request.Time);
        var suffix = NormalizeSuffix(request.UrlSuffix);
        RequireFields(template, eventName, whenDate, whenTime);

        var users = await _db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(user => user.DeletedAt == null && ids.Contains(user.Id))
            .Select(user => new { user.Id, user.Name, user.WhatsAppNoticesEnabled })
            .ToListAsync(ct);
        var links = await _db.WhatsAppLinks.IgnoreQueryFilters().AsNoTracking()
            .Where(link => link.DeletedAt == null && ids.Contains(link.UsuarioId) && link.PhoneE164 != "")
            .Select(link => new { link.UsuarioId, link.PhoneE164 })
            .ToListAsync(ct);
        var phoneByUser = links
            .GroupBy(link => link.UsuarioId)
            .ToDictionary(group => group.Key, group => group.First().PhoneE164);

        var sent = 0;
        var skipped = 0;
        var failed = 0;
        string? detail = null;
        foreach (var user in users)
        {
            if (!user.WhatsAppNoticesEnabled || !phoneByUser.TryGetValue(user.Id, out var phone))
            {
                skipped++;
                continue;
            }

            var body = Body(template, FirstName(user.Name), eventName, whenDate, whenTime);
            var result = await _whatsApp.SendTemplateAsync(phone, TemplateName(template), body, suffix, ct);
            if (result.Sent)
                sent++;
            else
            {
                failed++;
                detail ??= result.Error;
            }
        }

        var missing = ids.Count - users.Count;
        if (missing > 0)
            skipped += missing;

        return new LiveBroadcastResult(ids.Count, sent, skipped, failed, sent == 0 && failed > 0 ? detail : null);
    }

    private static void RequireFields(string template, string eventName, string whenDate, string whenTime)
    {
        if (template is not ("convite" or "confirmacao" or "lembrete" or "agora"))
            throw new ValidationException("template", "Modelo inválido.");
        if (eventName.Length == 0)
            throw new ValidationException("eventName", "Informe o nome da live.");
        if (template is "convite" or "confirmacao" && whenDate.Length == 0)
            throw new ValidationException("date", "Informe a data.");
        if (template is "convite" or "confirmacao" or "lembrete" && whenTime.Length == 0)
            throw new ValidationException("time", "Informe o horário.");
    }

    private static string TemplateName(string template) => template switch
    {
        "confirmacao" => "conora_live_confirmacao",
        "lembrete" => "conora_live_lembrete",
        "agora" => "conora_live_agora",
        _ => "conora_live"
    };

    private static IReadOnlyList<string> Body(string template, string name, string eventName, string whenDate, string whenTime)
        => template switch
        {
            "lembrete" => [name, eventName, whenTime],
            "agora" => [name, eventName],
            _ => [name, eventName, whenDate, whenTime]
        };

    private static string FirstName(string? name)
    {
        var clean = Clean(name);
        if (clean.Length == 0)
            return "você";
        var space = clean.IndexOf(' ');
        return space < 0 ? clean : clean[..space];
    }

    private static string Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "";
        var text = value.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return text.Length <= 200 ? text : text[..200];
    }

    private static string NormalizeSuffix(string? value)
    {
        var text = Clean(value).TrimStart('/');
        const string prefix = "https://conora.com.br/";
        if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            text = text[prefix.Length..];
        text = text.TrimStart('/');
        if (text.Length == 0 || !SuffixPattern.IsMatch(text))
            throw new ValidationException("urlSuffix", "Informe o final do link, como live/organizacao-financeira.");
        return text;
    }
}
