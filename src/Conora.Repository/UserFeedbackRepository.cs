using Conora.Domain.Entities;
using Conora.Domain.Enums;
using Conora.Domain.Ports;
using Conora.Infrastructure.Persistence;
using Conora.Repository.Interface;
using Microsoft.EntityFrameworkCore;

namespace Conora.Repository;

public sealed class UserFeedbackRepository : BaseRepository<UserFeedback>, IUserFeedbackRepository
{
    public UserFeedbackRepository(AppDbContext context, ITenantContext tenant) : base(context, tenant)
    {
    }

    public async Task<IReadOnlyList<UserFeedback>> ListMineAsync(Guid usuarioId, int take, CancellationToken ct = default)
        => await MineQuery()
            .Where(f => f.UsuarioId == usuarioId)
            .OrderByDescending(f => f.CreatedAt)
            .Take(take)
            .ToListAsync(ct);

    public Task<UserFeedback?> GetMineAsync(Guid id, Guid usuarioId, CancellationToken ct = default)
        => MineQuery().FirstOrDefaultAsync(f => f.Id == id && f.UsuarioId == usuarioId, ct);

    public Task<UserFeedback?> GetMineTrackedAsync(Guid id, Guid usuarioId, CancellationToken ct = default)
        => Set
            .Include(f => f.Messages.Where(m => m.DeletedAt == null))
            .ThenInclude(m => m.Ratings)
            .FirstOrDefaultAsync(f => f.Id == id && f.UsuarioId == usuarioId, ct);

    public Task<UserFeedback?> GetMineWithReplyAsync(Guid id, Guid usuarioId, CancellationToken ct = default)
        => Set
            .Include(f => f.Messages.Where(m => m.DeletedAt == null))
            .FirstOrDefaultAsync(
                f => f.Id == id && f.UsuarioId == usuarioId && f.Resposta != null,
                ct);

    public async Task<IReadOnlyList<UserFeedbackMessage>> ListMessagesAdminAsync(
        Guid feedbackId, CancellationToken ct = default)
        => await Context.Set<UserFeedbackMessage>().IgnoreQueryFilters().AsNoTracking()
            .Include(m => m.Ratings)
            .Where(m => m.UserFeedbackId == feedbackId && m.DeletedAt == null)
            .OrderBy(m => m.CreatedAt)
            .ToListAsync(ct);

    public void MarkInserted(ModelBase entity)
        => Context.Entry(entity).State = EntityState.Added;

    private IQueryable<UserFeedback> MineQuery()
        => Set.AsNoTracking()
            .Include(f => f.Messages.Where(m => m.DeletedAt == null))
            .ThenInclude(m => m.Ratings);

    public async Task<IReadOnlyList<UserFeedback>> ListAdminAsync(
        Guid? usuarioId,
        FeedbackStatus? status,
        DateTime? from,
        DateTime? to,
        string? modulo,
        int? nota,
        int? notaMin,
        int take,
        CancellationToken ct = default)
    {
        take = Math.Clamp(take, 1, 500);
        var query = Set.IgnoreQueryFilters().AsNoTracking()
            .Where(f => f.DeletedAt == null);

        if (usuarioId.HasValue)
            query = query.Where(f => f.UsuarioId == usuarioId.Value);
        if (status.HasValue)
            query = query.Where(f => f.Status == status.Value);
        if (from.HasValue)
            query = query.Where(f => f.CreatedAt >= from.Value);
        if (to.HasValue)
            query = query.Where(f => f.CreatedAt <= to.Value);
        if (!string.IsNullOrWhiteSpace(modulo))
            query = query.Where(f => f.Modulo == modulo.Trim());
        if (nota is >= 1 and <= 5)
            query = query.Where(f => f.Nota == nota.Value);
        else if (notaMin is >= 1 and <= 5)
            query = query.Where(f => f.Nota >= notaMin.Value);

        return await query
            .OrderByDescending(f => f.CreatedAt)
            .Take(take)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<(Guid UsuarioId, string UsuarioNome)>> ListAdminUsuariosAsync(
        CancellationToken ct = default)
    {
        var rows = await Set.IgnoreQueryFilters().AsNoTracking()
            .Where(f => f.DeletedAt == null)
            .GroupBy(f => new { f.UsuarioId, f.UsuarioNome })
            .Select(g => new { g.Key.UsuarioId, g.Key.UsuarioNome })
            .OrderBy(x => x.UsuarioNome)
            .ToListAsync(ct);
        return rows.Select(x => (x.UsuarioId, x.UsuarioNome)).ToList();
    }

    public Task<UserFeedback?> GetAdminAsync(Guid id, CancellationToken ct = default)
        => Set.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == id && f.DeletedAt == null, ct);

    public async Task<UserFeedback?> MarkReadAdminAsync(
        Guid id, Guid adminId, string adminNome, DateTime when, CancellationToken ct = default)
    {
        await Set.IgnoreQueryFilters()
            .Where(f => f.Id == id && f.DeletedAt == null && f.Status == FeedbackStatus.Novo)
            .ExecuteUpdateAsync(s => s
                .SetProperty(f => f.Status, FeedbackStatus.Lido)
                .SetProperty(f => f.LidoPorUsuarioId, adminId)
                .SetProperty(f => f.LidoPorUsuarioNome, adminNome)
                .SetProperty(f => f.LidoEm, when)
                .SetProperty(f => f.UpdatedAt, when)
                .SetProperty(f => f.Version, f => f.Version + 1), ct);

        return await GetAdminAsync(id, ct);
    }

    public Task MarkUserMessagesReadAdminAsync(
        Guid feedbackId, Guid adminId, string adminNome, DateTime when, CancellationToken ct = default)
        => Context.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE user_feedback_messages
            SET "LidaEm" = {when},
                "LidoPorUsuarioId" = {adminId},
                "LidoPorUsuarioNome" = {adminNome},
                "UpdatedAt" = {when},
                "Version" = "Version" + 1
            WHERE "UserFeedbackId" = {feedbackId}
              AND "Autor" = {(int)FeedbackAuthor.Usuario}
              AND "DeletedAt" IS NULL
              AND "LidaEm" IS NULL
            """, ct);

    public async Task<UserFeedback?> ReplyAdminAsync(
        Guid id, Guid adminId, string adminNome, string resposta, DateTime when, CancellationToken ct = default)
    {
        var current = await GetAdminAsync(id, ct);
        if (current is null)
            return null;

        var messageId = Guid.CreateVersion7();
        var autor = (int)FeedbackAuthor.Suporte;
        await Context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO user_feedback_messages (
                "Id", "UsuarioId", "UserFeedbackId", "Autor", "Texto", "AutorUsuarioId", "AutorNome",
                "LidaEm", "Version", "CreatedAt", "UpdatedAt", "DeletedAt")
            VALUES (
                {messageId}, {current.UsuarioId}, {id}, {autor}, {resposta}, {adminId}, {adminNome},
                {(DateTime?)null}, {1L}, {when}, {when}, {(DateTime?)null})
            """, ct);

        if (current.Status == FeedbackStatus.Novo)
        {
            await Set.IgnoreQueryFilters()
                .Where(f => f.Id == id && f.DeletedAt == null)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(f => f.Status, FeedbackStatus.Respondido)
                    .SetProperty(f => f.LidoPorUsuarioId, adminId)
                    .SetProperty(f => f.LidoPorUsuarioNome, adminNome)
                    .SetProperty(f => f.LidoEm, when)
                    .SetProperty(f => f.Resposta, resposta)
                    .SetProperty(f => f.RespondidoPorUsuarioId, adminId)
                    .SetProperty(f => f.RespondidoPorUsuarioNome, adminNome)
                    .SetProperty(f => f.RespondidoEm, when)
                    .SetProperty(f => f.RespostaLidaEm, (DateTime?)null)
                    .SetProperty(f => f.UpdatedAt, when)
                    .SetProperty(f => f.Version, f => f.Version + 1), ct);
        }
        else
        {
            await Set.IgnoreQueryFilters()
                .Where(f => f.Id == id && f.DeletedAt == null)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(f => f.Status, FeedbackStatus.Respondido)
                    .SetProperty(f => f.Resposta, resposta)
                    .SetProperty(f => f.RespondidoPorUsuarioId, adminId)
                    .SetProperty(f => f.RespondidoPorUsuarioNome, adminNome)
                    .SetProperty(f => f.RespondidoEm, when)
                    .SetProperty(f => f.RespostaLidaEm, (DateTime?)null)
                    .SetProperty(f => f.UpdatedAt, when)
                    .SetProperty(f => f.Version, f => f.Version + 1), ct);
        }

        return await GetAdminAsync(id, ct);
    }
}
