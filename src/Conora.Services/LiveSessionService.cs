using Conora.Domain.Entities;
using Conora.Domain.Enums;
using Conora.Domain.Exceptions;
using Conora.Infrastructure.Persistence;
using Conora.Services.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Conora.Services;

public sealed class LiveSessionService
{
    private readonly AppDbContext _db;

    public LiveSessionService(AppDbContext db) => _db = db;

    public async Task<IReadOnlyList<LiveSessionSummary>> ListAsync(CancellationToken ct)
    {
        var sessions = await _db.LiveSessions.AsNoTracking()
            .Where(s => s.DeletedAt == null)
            .OrderByDescending(s => s.CreatedAt)
            .ToListAsync(ct);

        var result = new List<LiveSessionSummary>(sessions.Count);
        foreach (var session in sessions)
            result.Add(await ToSummaryAsync(session, ct));
        return result;
    }

    public async Task<LiveSessionDetail?> GetAsync(Guid id, CancellationToken ct)
    {
        var session = await FindTrackedAsync(id, ct, track: false);
        return session is null ? null : await ToDetailAsync(session, ct);
    }

    public async Task<LiveSessionDetail> CreateAsync(LiveSessionUpsertRequest request, CancellationToken ct)
    {
        var slug = await UniqueSlugAsync(LiveSession.SlugFromTitle(request.Theme), null, ct);
        var promo = string.IsNullOrWhiteSpace(request.PromoPath) ? "live/" + slug : request.PromoPath;

        var session = LiveSession.Create(
            request.Theme,
            request.EventDate,
            request.EventTime,
            request.Script ?? "",
            promo,
            request.ExternalUrl ?? "",
            request.YoutubeUrl ?? "",
            request.Headline,
            request.Subheadline,
            request.Urgency,
            request.Guarantee,
            MapFaq(request.Faq),
            MapTestimonials(request.Testimonials),
            slug);

        _db.LiveSessions.Add(session);
        await _db.SaveChangesAsync(ct);
        return await ToDetailAsync(session, ct);
    }

    public async Task<LiveSessionDetail?> UpdateAsync(Guid id, LiveSessionUpsertRequest request, CancellationToken ct)
    {
        var session = await FindTrackedAsync(id, ct, track: true);
        if (session is null)
            return null;

        var slug = await UniqueSlugAsync(LiveSession.SlugFromTitle(request.Theme), id, ct);
        var promo = string.IsNullOrWhiteSpace(request.PromoPath) ? "live/" + slug : request.PromoPath;

        session.Update(
            request.Theme,
            request.EventDate,
            request.EventTime,
            request.Script ?? "",
            promo,
            request.ExternalUrl ?? "",
            request.YoutubeUrl ?? "",
            request.Headline,
            request.Subheadline,
            request.Urgency,
            request.Guarantee,
            MapFaq(request.Faq),
            MapTestimonials(request.Testimonials),
            slug);

        await _db.SaveChangesAsync(ct);
        return await ToDetailAsync(session, ct);
    }

    public async Task<LiveSessionDetail?> CancelAsync(Guid id, CancellationToken ct)
    {
        var session = await FindTrackedAsync(id, ct, track: true);
        if (session is null)
            return null;

        session.Cancel();
        await _db.SaveChangesAsync(ct);
        return await ToDetailAsync(session, ct);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct)
    {
        var session = await FindTrackedAsync(id, ct, track: true);
        if (session is null)
            return false;

        session.DeletedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> RemoveLeadAsync(Guid liveId, Guid leadId, CancellationToken ct)
    {
        var lead = await _db.LiveLeads
            .FirstOrDefaultAsync(l => l.Id == leadId && l.LiveSessionId == liveId && l.DeletedAt == null, ct);
        if (lead is null)
            return false;

        lead.SoftRemove();
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<LivePublicPage?> GetPublicAsync(string code, Guid? viewerUserId, CancellationToken ct)
    {
        var session = await FindByCodeAsync(code, ct);
        if (session is null || session.Status == LiveSessionStatus.Cancelled)
            return null;

        var confirmed = await ActiveLeads(session.Id)
            .Where(l => l.Kind == LiveLeadKind.Confirmed)
            .OrderBy(l => l.CreatedAt)
            .ToListAsync(ct);

        string? knownName = null;
        string? knownEmail = null;
        string? knownPhone = null;
        var isUser = false;
        if (viewerUserId is Guid uid)
        {
            var user = await _db.Users.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == uid && u.DeletedAt == null, ct);
            if (user is not null)
            {
                isUser = true;
                knownName = user.Name;
                knownEmail = user.Email;
                knownPhone = user.Phone;
            }
        }

        var showProof = confirmed.Count >= 20;
        return new LivePublicPage(
            session.Code,
            session.Theme,
            session.Headline,
            session.Subheadline,
            session.Urgency,
            session.Guarantee,
            session.EventDate,
            session.EventTime,
            session.Script,
            session.YoutubeUrl,
            MapFaqDto(session.Faq),
            MapTestimonialsDto(session.Testimonials),
            ExternalUrlAfterConfirm: null,
            confirmed.Count,
            showProof,
            showProof
                ? confirmed.Select(l => LiveLead.MaskedName(l.Name)).Where(n => n.Length > 0).Take(40).ToList()
                : Array.Empty<string>(),
            isUser,
            knownName,
            knownEmail,
            knownPhone);
    }

    /// <returns>null if live missing/cancelled; true when a named click was stored; false when skipped (no name).</returns>
    public async Task<bool?> RecordClickAsync(string code, LiveClickRequest request, Guid? viewerUserId, CancellationToken ct)
    {
        var session = await FindByCodeAsync(code, ct);
        if (session is null || session.Status == LiveSessionStatus.Cancelled)
            return null;

        string? name = null;
        string? email = null;
        string? phone = null;
        var isUser = false;
        Guid? userId = null;
        if (viewerUserId is Guid uid)
        {
            var user = await _db.Users.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == uid && u.DeletedAt == null, ct);
            if (user is not null)
            {
                isUser = true;
                userId = user.Id;
                name = user.Name;
                email = user.Email;
                phone = user.Phone;
            }
        }

        // Page-view clicks for anonymous visitors have no form data; do not store empty-name leads.
        if (string.IsNullOrWhiteSpace(name))
            return false;

        _db.LiveLeads.Add(LiveLead.RecordClick(
            session.Id,
            name,
            email,
            phone,
            isUser,
            userId,
            request.Source));
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<LiveConfirmResponse?> ConfirmAsync(
        string code,
        LiveConfirmRequest request,
        Guid? viewerUserId,
        CancellationToken ct)
    {
        var session = await FindByCodeAsync(code, ct);
        if (session is null || session.Status == LiveSessionStatus.Cancelled)
            return null;

        string name;
        string email;
        string phone;
        var isUser = false;
        Guid? userId = null;

        if (viewerUserId is Guid uid)
        {
            var user = await _db.Users.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == uid && u.DeletedAt == null, ct);
            if (user is not null)
            {
                isUser = true;
                userId = user.Id;
                name = string.IsNullOrWhiteSpace(user.Name) ? (request.Name ?? "") : user.Name;
                email = string.IsNullOrWhiteSpace(user.Email) ? (request.Email ?? "") : user.Email;
                phone = string.IsNullOrWhiteSpace(user.Phone) ? (request.Phone ?? "") : user.Phone!;
            }
            else
            {
                name = request.Name ?? "";
                email = request.Email ?? "";
                phone = request.Phone ?? "";
            }
        }
        else
        {
            name = request.Name ?? "";
            email = request.Email ?? "";
            phone = request.Phone ?? "";

            var match = await _db.Users.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(
                    u => u.DeletedAt == null && u.Email.ToLower() == email.Trim().ToLower(),
                    ct);
            if (match is not null)
            {
                isUser = true;
                userId = match.Id;
                if (string.IsNullOrWhiteSpace(name))
                    name = match.Name;
                if (string.IsNullOrWhiteSpace(phone))
                    phone = match.Phone ?? "";
                email = match.Email;
            }
        }

        var existing = await ActiveLeads(session.Id)
            .FirstOrDefaultAsync(
                l => l.Kind == LiveLeadKind.Confirmed
                    && l.Email == email.Trim().ToLowerInvariant(),
                ct);
        if (existing is not null)
        {
            return new LiveConfirmResponse(true, session.ExternalUrl, LiveLead.MaskedName(existing.Name));
        }

        var lead = LiveLead.Confirm(session.Id, name, email, phone, isUser, userId, request.Source);
        _db.LiveLeads.Add(lead);
        await _db.SaveChangesAsync(ct);
        return new LiveConfirmResponse(true, session.ExternalUrl, LiveLead.MaskedName(lead.Name));
    }

    private async Task<LiveSession?> FindTrackedAsync(Guid id, CancellationToken ct, bool track)
    {
        var query = track ? _db.LiveSessions.AsQueryable() : _db.LiveSessions.AsNoTracking();
        return await query.FirstOrDefaultAsync(s => s.Id == id && s.DeletedAt == null, ct);
    }

    private async Task<LiveSession?> FindByCodeAsync(string code, CancellationToken ct)
    {
        var clean = (code ?? "").Trim().ToLowerInvariant();
        if (clean.Length == 0)
            return null;
        return await _db.LiveSessions.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Code == clean && s.DeletedAt == null, ct);
    }

    private async Task<bool> CodeTakenAsync(string code, Guid? exceptId, CancellationToken ct)
    {
        var clean = code.Trim().ToLowerInvariant();
        return await _db.LiveSessions.AsNoTracking()
            .AnyAsync(
                s => s.DeletedAt == null && s.Code == clean && (exceptId == null || s.Id != exceptId),
                ct);
    }

    private async Task<string> UniqueSlugAsync(string baseSlug, Guid? exceptId, CancellationToken ct)
    {
        var slug = baseSlug;
        for (var i = 2; await CodeTakenAsync(slug, exceptId, ct); i++)
            slug = $"{baseSlug}-{i}";
        return slug;
    }

    private IQueryable<LiveLead> ActiveLeads(Guid liveId) =>
        _db.LiveLeads.AsNoTracking()
            .Where(l => l.LiveSessionId == liveId && l.DeletedAt == null);

    private async Task<LiveSessionIndex> BuildIndexAsync(Guid liveId, CancellationToken ct)
    {
        var leads = await ActiveLeads(liveId).ToListAsync(ct);
        var clicks = leads.Count(l => l.Kind == LiveLeadKind.Click);
        var confirmed = leads.Where(l => l.Kind == LiveLeadKind.Confirmed).ToList();
        var users = confirmed.Count(l => l.IsConoraUser);
        var nonUsers = confirmed.Count - users;
        var percent = clicks == 0 ? 0 : Math.Round(100.0 * confirmed.Count / clicks, 1);

        var audits = await _db.LiveAuditMessages.AsNoTracking()
            .Where(a => a.LiveSessionId == liveId && a.DeletedAt == null && a.Channel == LiveAuditChannel.WhatsApp)
            .GroupBy(a => a.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        int Count(LiveAuditStatus status) => audits.FirstOrDefault(a => a.Status == status)?.Count ?? 0;

        return new LiveSessionIndex(
            clicks,
            confirmed.Count,
            users,
            nonUsers,
            percent,
            Count(LiveAuditStatus.Pending),
            Count(LiveAuditStatus.Sent),
            Count(LiveAuditStatus.Failed));
    }

    private async Task<LiveSessionSummary> ToSummaryAsync(LiveSession session, CancellationToken ct) =>
        new(
            session.Id,
            session.Code,
            session.Theme,
            session.EventDate,
            session.EventTime,
            session.Status.ToString(),
            session.PromoUrl(),
            await BuildIndexAsync(session.Id, ct));

    private async Task<LiveSessionDetail> ToDetailAsync(LiveSession session, CancellationToken ct)
    {
        var leads = await ActiveLeads(session.Id)
            .OrderByDescending(l => l.CreatedAt)
            .ToListAsync(ct);

        LiveLeadRow Map(LiveLead l) => new(
            l.Id,
            l.Kind.ToString(),
            l.Name,
            LiveLead.MaskedName(l.Name),
            l.Email,
            l.Phone,
            l.IsConoraUser,
            l.Source,
            l.CreatedAt);

        return new LiveSessionDetail(
            session.Id,
            session.Code,
            session.Theme,
            session.Headline,
            session.Subheadline,
            session.Urgency,
            session.Guarantee,
            session.EventDate,
            session.EventTime,
            session.Script,
            session.PromoPath,
            session.PromoUrl(),
            session.ExternalUrl,
            session.YoutubeUrl,
            MapFaqDto(session.Faq),
            MapTestimonialsDto(session.Testimonials),
            session.Status.ToString(),
            await BuildIndexAsync(session.Id, ct),
            leads.Where(l => l.Kind == LiveLeadKind.Click).Select(Map).ToList(),
            leads.Where(l => l.Kind == LiveLeadKind.Confirmed).Select(Map).ToList());
    }

    private static List<LiveFaqItem> MapFaq(IReadOnlyList<LiveFaqItemDto>? faq) =>
        (faq ?? Array.Empty<LiveFaqItemDto>())
            .Select(item => new LiveFaqItem(item.Question ?? "", item.Answer ?? ""))
            .ToList();

    private static IReadOnlyList<LiveFaqItemDto> MapFaqDto(IEnumerable<LiveFaqItem>? faq) =>
        (faq ?? Array.Empty<LiveFaqItem>())
            .Where(item => !item.IsEmpty)
            .Select(item => new LiveFaqItemDto(item.Question, item.Answer))
            .ToList();

    private static List<LiveTestimonialItem> MapTestimonials(IReadOnlyList<LiveTestimonialItemDto>? items) =>
        (items ?? Array.Empty<LiveTestimonialItemDto>())
            .Select(item => new LiveTestimonialItem(item.Name ?? "", item.Text ?? "", item.PhotoUrl))
            .ToList();

    private static IReadOnlyList<LiveTestimonialItemDto> MapTestimonialsDto(IEnumerable<LiveTestimonialItem>? items) =>
        (items ?? Array.Empty<LiveTestimonialItem>())
            .Where(item => !item.IsEmpty)
            .Select(item => new LiveTestimonialItemDto(
                item.Name,
                item.Text,
                string.IsNullOrWhiteSpace(item.PhotoUrl) ? null : item.PhotoUrl))
            .ToList();

}
