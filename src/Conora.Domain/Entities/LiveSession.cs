using System.Globalization;
using System.Text;
using Conora.Domain.Enums;
using Conora.Domain.Exceptions;

namespace Conora.Domain.Entities;

/// <summary>Console live session. Global (no tenant). Public page is /live/{Code}.</summary>
public class LiveSession : ModelBase
{
    public string Code { get; private set; } = "";
    public string Theme { get; private set; } = "";
    /// <summary>Optional sales headline on the public page; falls back to <see cref="Theme"/>.</summary>
    public string Headline { get; private set; } = "";
    /// <summary>Optional support line under the headline on the public page.</summary>
    public string Subheadline { get; private set; } = "";
    /// <summary>Optional urgency line (e.g. last seats).</summary>
    public string Urgency { get; private set; } = "";
    /// <summary>Optional guarantee / reassurance seal text.</summary>
    public string Guarantee { get; private set; } = "";
    public string EventDate { get; private set; } = "";
    public string EventTime { get; private set; } = "";
    public string Script { get; private set; } = "";
    /// <summary>Path after https://conora.com.br/ — usually live/{Code}.</summary>
    public string PromoPath { get; private set; } = "";
    public string ExternalUrl { get; private set; } = "";
    public string YoutubeUrl { get; private set; } = "";
    /// <summary>Up to three FAQ pairs shown on the public live page.</summary>
    public List<LiveFaqItem> Faq { get; private set; } = new();
    /// <summary>Up to three testimonial cards on the public live page.</summary>
    public List<LiveTestimonialItem> Testimonials { get; private set; } = new();
    public LiveSessionStatus Status { get; private set; }

    private LiveSession()
    {
    }

    public static LiveSession Create(
        string theme,
        string eventDate,
        string eventTime,
        string script,
        string promoPath,
        string externalUrl,
        string youtubeUrl,
        string? headline = null,
        string? subheadline = null,
        string? urgency = null,
        string? guarantee = null,
        IEnumerable<LiveFaqItem>? faq = null,
        IEnumerable<LiveTestimonialItem>? testimonials = null,
        string? slug = null)
    {
        var title = Require(theme, "theme", 200);
        var code = NormalizeCode(string.IsNullOrWhiteSpace(slug) ? SlugFromTitle(title) : slug);
        return new()
        {
            Code = code,
            Theme = title,
            Headline = NormalizeOptional(headline, "headline", 200),
            Subheadline = NormalizeOptional(subheadline, "subheadline", 280),
            Urgency = NormalizeOptional(urgency, "urgency", 120),
            Guarantee = NormalizeOptional(guarantee, "guarantee", 280),
            EventDate = Require(eventDate, "eventDate", 40),
            EventTime = Require(eventTime, "eventTime", 40),
            Script = (script ?? "").Trim(),
            PromoPath = NormalizePromoPath(promoPath, code),
            ExternalUrl = (externalUrl ?? "").Trim(),
            YoutubeUrl = (youtubeUrl ?? "").Trim(),
            Faq = NormalizeFaq(faq),
            Testimonials = NormalizeTestimonials(testimonials),
            Status = LiveSessionStatus.Scheduled,
        };
    }

    public void Update(
        string theme,
        string eventDate,
        string eventTime,
        string script,
        string promoPath,
        string externalUrl,
        string youtubeUrl,
        string? headline = null,
        string? subheadline = null,
        string? urgency = null,
        string? guarantee = null,
        IEnumerable<LiveFaqItem>? faq = null,
        IEnumerable<LiveTestimonialItem>? testimonials = null,
        string? slug = null)
    {
        if (Status == LiveSessionStatus.Cancelled)
            throw new ValidationException("status", "Live cancelada não pode ser editada.");

        Theme = Require(theme, "theme", 200);
        if (!string.IsNullOrWhiteSpace(slug))
            Code = NormalizeCode(slug);
        Headline = NormalizeOptional(headline, "headline", 200);
        Subheadline = NormalizeOptional(subheadline, "subheadline", 280);
        Urgency = NormalizeOptional(urgency, "urgency", 120);
        Guarantee = NormalizeOptional(guarantee, "guarantee", 280);
        EventDate = Require(eventDate, "eventDate", 40);
        EventTime = Require(eventTime, "eventTime", 40);
        Script = (script ?? "").Trim();
        PromoPath = NormalizePromoPath(promoPath, Code);
        ExternalUrl = (externalUrl ?? "").Trim();
        YoutubeUrl = (youtubeUrl ?? "").Trim();
        Faq = NormalizeFaq(faq);
        Testimonials = NormalizeTestimonials(testimonials);
    }

    /// <summary>Public page title: sales headline when set, otherwise theme.</summary>
    public string DisplayHeadline() => Headline.Length > 0 ? Headline : Theme;

    /// <summary>Title → URL slug: lowercase, no accents, spaces to hyphens.</summary>
    public static string SlugFromTitle(string title)
    {
        var raw = (title ?? "").Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var chars = new char[raw.Length];
        var n = 0;
        foreach (var c in raw)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category == UnicodeCategory.NonSpacingMark)
                continue;
            if (char.IsLetterOrDigit(c))
                chars[n++] = c;
            else if (((c is ' ' or '-' or '_') || char.IsWhiteSpace(c)) && n > 0 && chars[n - 1] != '-')
                chars[n++] = '-';
        }

        var slug = new string(chars, 0, n).Trim('-');
        if (slug.Length < 2)
            slug = "live-" + DateTime.UtcNow.ToString("MMdd");
        if (slug.Length > 80)
            slug = slug[..80].TrimEnd('-');
        return slug;
    }

    public void Cancel()
    {
        if (Status == LiveSessionStatus.Cancelled)
            return;
        if (Status == LiveSessionStatus.Ended)
            throw new ValidationException("status", "Live encerrada não pode ser cancelada.");
        Status = LiveSessionStatus.Cancelled;
    }

    public void MarkInProgress() => Status = LiveSessionStatus.InProgress;

    public void MarkEnded() => Status = LiveSessionStatus.Ended;

    public string PromoUrl() => "https://conora.com.br/" + PromoPath.TrimStart('/');

    private static string NormalizeCode(string? code)
    {
        var clean = (code ?? "").Trim().ToLowerInvariant();
        if (clean.Length < 2 || clean.Length > 80)
            throw new ValidationException("code", "O endereço da live precisa ter de 2 a 80 caracteres.");
        foreach (var c in clean)
        {
            if (char.IsLetterOrDigit(c) || c is '-' or '_')
                continue;
            throw new ValidationException("code", "O endereço só pode ter letras, números ou hífen.");
        }

        return clean;
    }

    private static string NormalizePromoPath(string? promoPath, string code)
    {
        var path = (promoPath ?? "").Trim().TrimStart('/');
        if (path.Length == 0)
            path = "live/" + code;
        if (path.Length > 200)
            throw new ValidationException("promoPath", "Link da propaganda muito longo.");
        return path;
    }

    private static string Require(string? value, string field, int max)
    {
        var clean = (value ?? "").Trim();
        if (clean.Length == 0)
            throw new ValidationException(field, "Campo obrigatório.");
        if (clean.Length > max)
            throw new ValidationException(field, "Texto longo demais.");
        return clean;
    }

    private static string NormalizeOptional(string? value, string field, int max)
    {
        var clean = (value ?? "").Trim();
        if (clean.Length > max)
            throw new ValidationException(field, "Texto longo demais.");
        return clean;
    }

    private static List<LiveFaqItem> NormalizeFaq(IEnumerable<LiveFaqItem>? faq)
    {
        var items = new List<LiveFaqItem>();
        if (faq is null)
            return items;

        foreach (var raw in faq)
        {
            if (raw is null)
                continue;
            var question = (raw.Question ?? "").Trim();
            var answer = (raw.Answer ?? "").Trim();
            if (question.Length == 0 && answer.Length == 0)
                continue;
            if (question.Length == 0 || answer.Length == 0)
                throw new ValidationException("faq", "Cada FAQ precisa de pergunta e resposta.");
            if (question.Length > 200)
                throw new ValidationException("faq", "Pergunta do FAQ muito longa.");
            if (answer.Length > 2000)
                throw new ValidationException("faq", "Resposta do FAQ muito longa.");
            items.Add(new LiveFaqItem(question, answer));
            if (items.Count >= 3)
                break;
        }

        return items;
    }

    private static List<LiveTestimonialItem> NormalizeTestimonials(IEnumerable<LiveTestimonialItem>? testimonials)
    {
        var items = new List<LiveTestimonialItem>();
        if (testimonials is null)
            return items;

        foreach (var raw in testimonials)
        {
            if (raw is null)
                continue;
            var name = (raw.Name ?? "").Trim();
            var text = (raw.Text ?? "").Trim();
            var photo = (raw.PhotoUrl ?? "").Trim();
            if (name.Length == 0 && text.Length == 0 && photo.Length == 0)
                continue;
            if (name.Length == 0 || text.Length == 0)
                throw new ValidationException("testimonials", "Cada depoimento precisa de nome e texto.");
            if (name.Length > 120)
                throw new ValidationException("testimonials", "Nome do depoimento muito longo.");
            if (text.Length > 1000)
                throw new ValidationException("testimonials", "Texto do depoimento muito longo.");
            if (photo.Length > 500)
                throw new ValidationException("testimonials", "URL da foto muito longa.");
            items.Add(new LiveTestimonialItem(name, text, photo));
            if (items.Count >= 3)
                break;
        }

        return items;
    }
}
