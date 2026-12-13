using Conora.Domain.Entities;
using Conora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Conora.Services;

/// <summary>24-hour inbound window used only by the console free-text WhatsApp send.</summary>
public sealed class WhatsAppInboundWindowService
{
    private readonly AppDbContext _db;

    public WhatsAppInboundWindowService(AppDbContext db) => _db = db;

    public async Task TouchAsync(Guid usuarioId, string phoneE164, DateTime receivedAtUtc, CancellationToken ct)
    {
        if (usuarioId == Guid.Empty || string.IsNullOrWhiteSpace(phoneE164))
            return;

        var at = DateTime.SpecifyKind(receivedAtUtc, DateTimeKind.Utc);
        var row = await _db.WhatsAppInboundWindows
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(item => item.UsuarioId == usuarioId, ct);

        if (row is null)
            _db.WhatsAppInboundWindows.Add(WhatsAppInboundWindow.Open(usuarioId, phoneE164, at));
        else
            row.Touch(phoneE164, at);

        await _db.SaveChangesAsync(ct);
    }

    public async Task<bool> IsOpenAsync(Guid usuarioId, CancellationToken ct)
    {
        if (usuarioId == Guid.Empty)
            return false;

        var now = DateTime.UtcNow;
        return await _db.WhatsAppInboundWindows
            .IgnoreQueryFilters()
            .AsNoTracking()
            .AnyAsync(item => item.UsuarioId == usuarioId && item.ExpiresAtUtc > now, ct);
    }

    public async Task<int> PurgeExpiredAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        return await _db.WhatsAppInboundWindows
            .IgnoreQueryFilters()
            .Where(item => item.ExpiresAtUtc <= now)
            .ExecuteDeleteAsync(ct);
    }
}
