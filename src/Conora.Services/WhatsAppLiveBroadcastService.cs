using System.Globalization;
using System.Text.Json;
using Conora.Domain.Entities;
using Conora.Domain.Enums;
using Conora.Domain.Exceptions;
using Conora.Domain.Ports;
using Conora.Infrastructure.Persistence;
using Conora.Services.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Conora.Services;

/// <summary>
/// Queues and sends the approved live WhatsApp templates.
/// Skips anyone without the WhatsApp notice switch or a paired number.
/// </summary>
public sealed class WhatsAppLiveBroadcastService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly TimeZoneInfo Brazil = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "E. South America Standard Time" : "America/Sao_Paulo");

    private readonly AppDbContext _db;
    private readonly IWhatsAppMessenger _whatsApp;

    public WhatsAppLiveBroadcastService(AppDbContext db, IWhatsAppMessenger whatsApp)
    {
        _db = db;
        _whatsApp = whatsApp;
    }

    public async Task<LiveBroadcastJobResponse> ScheduleAsync(ScheduleLiveBroadcastRequest request, CancellationToken ct)
    {
        var templates = NormalizeTemplates(request.Templates);
        var ids = (request.UserIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0)
            throw new ValidationException("userIds", "Escolha ao menos um tipo de usuário com pessoas na lista.");

        var eventName = Clean(request.EventName);
        var whenDate = Clean(request.Date);
        var whenTime = Clean(request.Time);
        var liveUrl = NormalizeLiveUrl(request.UrlSuffix);
        foreach (var template in templates)
            RequireFields(template, eventName, whenDate, whenTime);

        var scheduledAtUtc = ParseScheduledLocal(request.ScheduledLocal);
        if (scheduledAtUtc <= DateTime.UtcNow.AddMinutes(-1))
            throw new ValidationException("scheduledLocal", "Informe data e hora futuras para o envio.");

        var groups = (request.AccessGroups ?? [])
            .Select(Clean)
            .Where(value => value.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var job = WhatsAppLiveBroadcastJob.Schedule(
            JsonSerializer.Serialize(templates, JsonOptions),
            JsonSerializer.Serialize(ids, JsonOptions),
            JsonSerializer.Serialize(groups, JsonOptions),
            eventName,
            whenDate,
            whenTime,
            liveUrl,
            scheduledAtUtc,
            ids.Count);

        _db.WhatsAppLiveBroadcastJobs.Add(job);
        await _db.SaveChangesAsync(ct);
        return ToResponse(job, templates, groups);
    }

    public async Task<IReadOnlyList<LiveBroadcastJobResponse>> ListAsync(CancellationToken ct)
    {
        var rows = await _db.WhatsAppLiveBroadcastJobs.AsNoTracking()
            .Where(job => job.DeletedAt == null)
            .OrderByDescending(job => job.ScheduledAtUtc)
            .Take(50)
            .ToListAsync(ct);
        return rows.Select(job => ToResponse(
            job,
            ReadStringList(job.TemplatesJson),
            ReadStringList(job.AccessGroupsJson))).ToList();
    }

    public async Task<LiveBroadcastJobResponse> CancelAsync(Guid id, CancellationToken ct)
    {
        var job = await _db.WhatsAppLiveBroadcastJobs
            .FirstOrDefaultAsync(row => row.Id == id && row.DeletedAt == null, ct)
            ?? throw new NotFoundException("Agendamento", id);
        job.Cancel();
        await _db.SaveChangesAsync(ct);
        return ToResponse(job, ReadStringList(job.TemplatesJson), ReadStringList(job.AccessGroupsJson));
    }

    public async Task<int> ProcessDueAsync(CancellationToken ct)
    {
        if (!_whatsApp.IsConfigured)
            return 0;

        var now = DateTime.UtcNow;
        var due = await _db.WhatsAppLiveBroadcastJobs
            .Where(job =>
                job.DeletedAt == null
                && job.Status == WhatsAppLiveBroadcastStatus.Scheduled
                && job.ScheduledAtUtc <= now)
            .OrderBy(job => job.ScheduledAtUtc)
            .Take(10)
            .ToListAsync(ct);

        var processed = 0;
        foreach (var job in due)
        {
            job.MarkSending();
            await _db.SaveChangesAsync(ct);

            try
            {
                var templates = ReadStringList(job.TemplatesJson);
                var ids = ReadGuidList(job.UserIdsJson);
                var sent = 0;
                var skipped = 0;
                var failed = 0;
                string? detail = null;
                foreach (var template in templates)
                {
                    var result = await SendToAccountPhoneAsync(
                        new LiveBroadcastRequest(
                            template,
                            ids,
                            job.EventName,
                            string.IsNullOrWhiteSpace(job.EventDate) ? null : job.EventDate,
                            string.IsNullOrWhiteSpace(job.EventTime) ? null : job.EventTime,
                            job.LiveUrl),
                        ct);
                    sent += result.Sent;
                    skipped += result.Skipped;
                    failed += result.Failed;
                    detail ??= result.Detail;
                }

                job.MarkSent(sent, skipped, failed, detail);
            }
            catch (Exception ex)
            {
                job.MarkFailed(Clean(ex.Message));
            }

            await _db.SaveChangesAsync(ct);
            processed++;
        }

        return processed;
    }

    public Task<LiveBroadcastResult> SendToAccountPhoneAsync(LiveBroadcastRequest request, CancellationToken ct)
        => SendAsync(request, ct, useAccountPhone: true);

    public async Task<LiveBroadcastResult> SendAsync(
        LiveBroadcastRequest request,
        CancellationToken ct,
        bool useAccountPhone = false)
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
        var welcome = template == "boasvindas";
        var liveUrl = welcome ? "" : NormalizeLiveUrl(request.UrlSuffix);
        RequireFields(template, eventName, whenDate, whenTime);

        var users = await _db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(user => user.DeletedAt == null && ids.Contains(user.Id))
            .Select(user => new { user.Id, user.Name, user.WhatsAppNoticesEnabled, user.Phone })
            .ToListAsync(ct);
        var phoneByUser = useAccountPhone
            ? users
                .Select(user => new { user.Id, Phone = OutboundPhone(user.Phone) })
                .Where(user => user.Phone is not null)
                .ToDictionary(user => user.Id, user => user.Phone!)
            : (await _db.WhatsAppLinks.IgnoreQueryFilters().AsNoTracking()
                .Where(link => link.DeletedAt == null && ids.Contains(link.UsuarioId) && link.PhoneE164 != "")
                .Select(link => new { link.UsuarioId, link.PhoneE164 })
                .ToListAsync(ct))
                .GroupBy(link => link.UsuarioId)
                .ToDictionary(group => group.Key, group => group.First().PhoneE164);
        var missingPhone = useAccountPhone
            ? "A pessoa não tem telefone cadastrado."
            : "A pessoa não tem WhatsApp vinculado.";

        var sent = 0;
        var skipped = 0;
        var failed = 0;
        string? detail = null;
        var messageIds = new List<string>();
        foreach (var user in users)
        {
            if (!user.WhatsAppNoticesEnabled)
            {
                skipped++;
                detail ??= "A pessoa não autorizou avisos no WhatsApp.";
                continue;
            }

            if (!phoneByUser.TryGetValue(user.Id, out var phone))
            {
                skipped++;
                detail ??= useAccountPhone && !string.IsNullOrWhiteSpace(user.Phone)
                    ? "Telefone cadastrado inválido. Não foi possível montar o número com o código 55."
                    : missingPhone;
                continue;
            }

            var body = Body(template, FirstName(user.Name), eventName, whenDate, whenTime);
            var button = welcome ? null : ButtonSuffix(liveUrl);
            var result = await _whatsApp.SendTemplateAsync(phone, TemplateName(template), body, button, ct);
            if (result.Sent)
            {
                sent++;
                if (!string.IsNullOrWhiteSpace(result.MessageId))
                    messageIds.Add(result.MessageId);
            }
            else
            {
                failed++;
                detail ??= result.Error ?? "O WhatsApp não aceitou a mensagem.";
            }
        }

        var missing = ids.Count - users.Count;
        if (missing > 0)
        {
            skipped += missing;
            detail ??= "Pessoa não encontrada.";
        }

        var outcome = DescribeOutcome(sent, detail, messageIds);
        return new LiveBroadcastResult(ids.Count, sent, skipped, failed, outcome);
    }

    private static string? OutboundPhone(string? raw) => WhatsAppLink.ToCloudDigits(raw);

    private static string DescribeOutcome(int sent, string? detail, IReadOnlyList<string> messageIds)
    {
        if (sent > 0)
        {
            var idText = messageIds.Count > 0
                ? "Identificador: " + string.Join(", ", messageIds)
                : "A Meta aceitou o envio, sem identificador.";
            return string.IsNullOrWhiteSpace(detail) ? idText : $"{idText}. {detail}";
        }

        return string.IsNullOrWhiteSpace(detail) ? "A mensagem não saiu." : detail;
    }

    private static IReadOnlyList<string> NormalizeTemplates(IReadOnlyList<string>? templates)
    {
        var list = (templates ?? [])
            .Select(value => (value ?? "").Trim().ToLowerInvariant())
            .Where(value => value.Length > 0)
            .Distinct()
            .ToList();
        if (list.Count == 0)
            throw new ValidationException("templates", "Escolha ao menos um tipo de mensagem.");
        foreach (var template in list)
        {
            if (template is not ("convite" or "confirmacao" or "lembrete" or "agora"))
                throw new ValidationException("templates", "Modelo inválido.");
        }

        return list;
    }

    private static DateTime ParseScheduledLocal(string? value)
    {
        var text = Clean(value);
        if (!DateTime.TryParseExact(
                text,
                ["yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss"],
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var local))
            throw new ValidationException("scheduledLocal", "Informe a data e a hora do envio.");

        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(unspecified, Brazil);
    }

    private static LiveBroadcastJobResponse ToResponse(
        WhatsAppLiveBroadcastJob job,
        IReadOnlyList<string> templates,
        IReadOnlyList<string> groups)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.SpecifyKind(job.ScheduledAtUtc, DateTimeKind.Utc),
            Brazil);
        return new LiveBroadcastJobResponse(
            job.Id,
            templates,
            groups,
            job.EventName,
            job.EventDate,
            job.EventTime,
            job.LiveUrl,
            local.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture),
            job.ScheduledAtUtc,
            job.Status.ToString(),
            job.Targeted,
            job.Sent,
            job.Skipped,
            job.Failed,
            job.Detail,
            job.CreatedAt);
    }

    private static List<string> ReadStringList(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<List<string>>(json, JsonOptions) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static List<Guid> ReadGuidList(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<List<Guid>>(json, JsonOptions) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static void RequireFields(string template, string eventName, string whenDate, string whenTime)
    {
        if (template is not ("convite" or "confirmacao" or "lembrete" or "agora" or "boasvindas"))
            throw new ValidationException("template", "Modelo inválido.");
        if (template == "boasvindas")
            return;
        if (eventName.Length == 0)
            throw new ValidationException("eventName", "Informe o nome da live.");
        if (template is "convite" or "confirmacao" && whenDate.Length == 0)
            throw new ValidationException("date", "Informe a data.");
        if (template is "convite" or "confirmacao" or "lembrete" && whenTime.Length == 0)
            throw new ValidationException("time", "Informe o horário.");
    }

    /// <summary>
    /// Approved template button is https://conora.com.br/{{1}}. Meta receives only the path.
    /// </summary>
    private static string ButtonSuffix(string liveUrl)
    {
        if (!Uri.TryCreate(liveUrl, UriKind.Absolute, out var uri)
            || (uri.Host != "conora.com.br" && uri.Host != "www.conora.com.br"))
        {
            throw new ValidationException(
                "urlSuffix",
                "O modelo aprovado só abre um link em https://conora.com.br/. Cole o link completo dessa página.");
        }

        var suffix = uri.AbsolutePath.TrimStart('/');
        if (uri.Query.Length > 1)
            suffix += uri.Query;
        if (suffix.Length == 0)
            throw new ValidationException("urlSuffix", "Informe o caminho depois de https://conora.com.br/.");
        return suffix;
    }

    private static string TemplateName(string template) => template switch
    {
        "confirmacao" => "conora_live_confirmacao",
        "lembrete" => "conora_live_lembrete",
        "agora" => "conora_live_agora",
        "boasvindas" => "conora_boas_vindas",
        _ => "conora_live"
    };

    private static IReadOnlyList<string> Body(string template, string name, string eventName, string whenDate, string whenTime)
        => template switch
        {
            "lembrete" => [name, eventName, whenTime],
            "agora" => [name, eventName],
            "boasvindas" => [name],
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

    /// <summary>Full live URL as typed — no host prefix is stripped or added.</summary>
    private static string NormalizeLiveUrl(string? value)
    {
        var text = (value ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (text.Length > 500)
            text = text[..500];
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            throw new ValidationException("urlSuffix", "Informe o link completo da live, como https://youtu.be/…");
        return text;
    }
}
