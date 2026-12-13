using Conora.Domain.Entities;
using Conora.Domain.Exceptions;
using Conora.Domain.Ports;
using Conora.Infrastructure.Email;
using Conora.Infrastructure.Persistence;
using Conora.Services.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Conora.Services;

/// <summary>Operator-only e-mail dispatch for safe catalog keys and a custom Conora-layout message.</summary>
public sealed class ConsoleEmailSendService
{
    private static readonly HashSet<string> AllowedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "boas-vindas",
        "degustacao",
        "orcamento-dia-1",
        "orcamento-dia-3",
        "uso-1",
        "uso-2",
        "uso-3",
        "uso-4",
        "uso-5",
        "uso-6",
        "hotmart",
        "personalizado",
    };

    private readonly AppDbContext _db;
    private readonly IEmailSender _email;
    private readonly IEmailSuppressionStore _suppressions;
    private readonly IConfiguration _config;

    public ConsoleEmailSendService(
        AppDbContext db,
        IEmailSender email,
        IEmailSuppressionStore suppressions,
        IConfiguration config)
    {
        _db = db;
        _email = email;
        _suppressions = suppressions;
        _config = config;
    }

    public static bool IsAllowed(string? key)
        => !string.IsNullOrWhiteSpace(key) && AllowedKeys.Contains(key.Trim());

    public async Task<ConsoleSendResult> SendAsync(ConsoleEmailSendRequest request, CancellationToken ct)
    {
        var key = (request.Key ?? "").Trim().ToLowerInvariant();
        if (!IsAllowed(key))
            throw new ValidationException("key", "Este e-mail não pode ser disparado pelo console.");

        var ids = (request.UserIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0)
            throw new ValidationException("userIds", "Escolha ao menos uma pessoa.");

        string? customSubject = null;
        string? customMessage = null;
        if (key == "personalizado")
        {
            customSubject = (request.Subject ?? "").Trim();
            customMessage = (request.Message ?? "").Trim();
            if (customSubject.Length == 0)
                throw new ValidationException("subject", "Informe o assunto.");
            if (customMessage.Length == 0)
                throw new ValidationException("message", "Informe a mensagem.");
            if (customSubject.Length > 200)
                customSubject = customSubject[..200];
            if (customMessage.Length > 4000)
                customMessage = customMessage[..4000];
        }

        var users = await _db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(user => user.DeletedAt == null && ids.Contains(user.Id))
            .Select(user => new { user.Id, user.Name, user.Email, user.EmailsEnabled })
            .ToListAsync(ct);

        var web = EmailLayoutFactory.PublicWebBase(_config);
        var sent = 0;
        var skipped = 0;
        var failed = 0;
        string? detail = null;

        foreach (var user in users)
        {
            if (string.IsNullOrWhiteSpace(user.Email))
            {
                skipped++;
                continue;
            }

            if (!user.EmailsEnabled || await _suppressions.IsSuppressedAsync(user.Email, ct))
            {
                skipped++;
                continue;
            }

            try
            {
                var built = key == "personalizado"
                    ? BuildCustom(FirstName(user.Name), customSubject!, customMessage!)
                    : BuildCatalog(key, FirstName(user.Name), web);

                await _email.SendAsync(user.Email, built.Subject, built.Content, ct);
                sent++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failed++;
                detail ??= Clean(ex.Message);
            }
        }

        var missing = ids.Count - users.Count;
        if (missing > 0)
            skipped += missing;

        return new ConsoleSendResult(ids.Count, sent, skipped, failed, sent == 0 && failed > 0 ? detail : null);
    }

    public EmailPreview? PreviewCustom(string subject, string message, string name)
    {
        var built = BuildCustom(FirstName(name), subject.Trim(), message.Trim());
        var html = EmailLayoutFactory.Create(_config).RenderHtml(built.Content);
        return new EmailPreview(built.Subject, html);
    }

    internal static ConoraEmail BuildCustom(string name, string subject, string message)
    {
        var paragraphs = new List<string> { $"Olá {name},", message };
        return new ConoraEmail(
            "personalizado",
            "Personalizado",
            subject,
            new EmailContent(subject, paragraphs)
            {
                Preheader = subject,
                Subtitle = "Vivendo bem o presente, planejando um futuro melhor.",
            });
    }

    private static ConoraEmail BuildCatalog(string key, string name, string web)
    {
        var root = string.IsNullOrWhiteSpace(web) ? "https://conora.com.br" : web.TrimEnd('/');
        return key switch
        {
            "boas-vindas" => ConoraEmailCatalog.Welcome(name, $"{root}/app/"),
            "degustacao" => ConoraEmailCatalog.Trial(name, $"{root}/app/plano"),
            "orcamento-dia-1" => ConoraEmailCatalog.BudgetNudgeDay1(name, $"{root}/app/orcamento"),
            "orcamento-dia-3" => ConoraEmailCatalog.BudgetNudgeDay3(name, $"{root}/app/orcamento"),
            "uso-1" => WithName(ConoraEmailCatalog.Lesson(1, root), name),
            "uso-2" => WithName(ConoraEmailCatalog.Lesson(2, root), name),
            "uso-3" => WithName(ConoraEmailCatalog.Lesson(3, root), name),
            "uso-4" => WithName(ConoraEmailCatalog.Lesson(4, root), name),
            "uso-5" => WithName(ConoraEmailCatalog.Lesson(5, root), name),
            "uso-6" => WithName(ConoraEmailCatalog.Lesson(6, root), name),
            "hotmart" => ConoraEmailCatalog.HotmartRelease(name),
            _ => throw new ValidationException("key", "Este e-mail não pode ser disparado pelo console."),
        };
    }

    /// <summary>Usage lessons use a fixed title; keep the body and put the name in the first paragraph.</summary>
    private static ConoraEmail WithName(ConoraEmail email, string name)
    {
        var paragraphs = email.Content.Paragraphs.ToList();
        paragraphs.Insert(0, $"Olá {name},");
        return email with
        {
            Content = email.Content with { Paragraphs = paragraphs }
        };
    }

    private static string FirstName(string? name)
    {
        var clean = (name ?? "").Trim();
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
        return text.Length <= 280 ? text : text[..280];
    }
}
