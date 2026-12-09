using Conora.Domain.Entities;
using Conora.Domain.Enums;
using Conora.Domain.Exceptions;
using Conora.Domain.Ports;
using Conora.Repository.Interface;
using Conora.Services.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Conora.Services;

public sealed class FeedbackService
{
    private readonly IUserFeedbackRepository _feedbacks;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;
    private readonly ITenantContext _tenant;
    private readonly IEmailSender? _email;
    private readonly PushNotificationService? _push;
    private readonly IConfiguration? _config;
    private readonly ILogger<FeedbackService>? _logger;
    private readonly ISlackNotifier? _slack;

    public FeedbackService(
        IUserFeedbackRepository feedbacks,
        IUserRepository users,
        IUnitOfWork uow,
        ITenantContext tenant,
        IEmailSender? email = null,
        PushNotificationService? push = null,
        IConfiguration? config = null,
        ILogger<FeedbackService>? logger = null,
        ISlackNotifier? slack = null)
    {
        _feedbacks = feedbacks;
        _users = users;
        _uow = uow;
        _tenant = tenant;
        _email = email;
        _push = push;
        _config = config;
        _logger = logger;
        _slack = slack;
    }

    public async Task<FeedbackResponse> CreateAsync(CreateFeedbackRequest request, CancellationToken ct)
    {
        var usuarioId = RequireUserId();
        var modulo = (request.Modulo ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(modulo) || modulo.Length > 80)
            throw new ValidationException("modulo", "Informe o módulo (até 80 caracteres).");

        var comentario = (request.Comentario ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(comentario))
            throw new ValidationException("comentario", "Comentário é obrigatório.");
        if (comentario.Length > 2000)
            throw new ValidationException("comentario", "Comentário deve ter no máximo 2000 caracteres.");

        if (request.Nota is < 0 or > 5)
            throw new ValidationException("nota", "Nota deve ser entre 1 e 5.");

        var user = await _users.GetByIdAsync(usuarioId, ct)
            ?? throw new UserNotFoundException(usuarioId);

        var rota = string.IsNullOrWhiteSpace(request.Rota) ? null : request.Rota.Trim();
        if (rota is { Length: > 200 })
            rota = rota[..200];

        var nome = string.IsNullOrWhiteSpace(user.Name) ? user.Email : user.Name;
        var entity = UserFeedback.Create(usuarioId, nome, modulo, rota, request.Plataforma ?? "Web", request.Nota, comentario);
        entity.SetContexto(request.Contexto);
        entity.AddUserMessage(comentario, DateTime.UtcNow);
        await _feedbacks.AddAsync(entity, ct);
        await _uow.SaveChangesAsync(ct);
        await NotifySlackAsync(entity, ct);
        return ToResponse(entity);
    }

    public async Task<FeedbackResponse?> AddMessageAsync(Guid id, PostFeedbackMessageRequest request, CancellationToken ct)
    {
        var usuarioId = RequireUserId();
        var texto = (request.Texto ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(texto))
            throw new ValidationException("texto", "Mensagem é obrigatória.");
        if (texto.Length > 2000)
            throw new ValidationException("texto", "Mensagem deve ter no máximo 2000 caracteres.");

        var entity = await _feedbacks.GetMineTrackedAsync(id, usuarioId, ct);
        if (entity is null)
            return null;

        var message = entity.AddUserMessage(texto, DateTime.UtcNow);
        _feedbacks.MarkInserted(message);
        await _uow.SaveChangesAsync(ct);
        return ToResponse(entity);
    }

    public async Task<FeedbackResponse?> RateMessageAsync(
        Guid id, Guid messageId, RateFeedbackMessageRequest request, CancellationToken ct)
    {
        var usuarioId = RequireUserId();
        if (request.Nota is < 1 or > 5)
            throw new ValidationException("nota", "Nota deve ser entre 1 e 5.");

        var entity = await _feedbacks.GetMineTrackedAsync(id, usuarioId, ct);
        var message = entity?.Messages.FirstOrDefault(m => m.Id == messageId && m.Autor == FeedbackAuthor.Suporte);
        if (entity is null || message is null)
            return null;

        var rating = message.Rate(usuarioId, request.Nota);
        if (rating.CreatedAt == default)
            _feedbacks.MarkInserted(rating);
        await _uow.SaveChangesAsync(ct);
        return ToResponse(entity);
    }

    public async Task<IReadOnlyList<FeedbackResponse>> ListMineAsync(CancellationToken ct)
    {
        var usuarioId = RequireUserId();
        var items = await _feedbacks.ListMineAsync(usuarioId, 50, ct);
        return items.Select(ToResponse).ToList();
    }

    public async Task<FeedbackResponse?> GetMineAsync(Guid id, CancellationToken ct)
    {
        var usuarioId = RequireUserId();
        var entity = await _feedbacks.GetMineAsync(id, usuarioId, ct);
        return entity is null ? null : ToResponse(entity);
    }

    public async Task<FeedbackResponse?> MarkReplyReadAsync(Guid id, CancellationToken ct)
    {
        var usuarioId = RequireUserId();
        var entity = await _feedbacks.GetMineWithReplyAsync(id, usuarioId, ct);
        if (entity is null)
            return null;

        entity.MarkReplyRead(DateTime.UtcNow);
        await _uow.SaveChangesAsync(ct);
        return ToResponse(entity);
    }

    public async Task<IReadOnlyList<ConsoleFeedbackResponse>> ListAdminAsync(
        Guid? usuarioId,
        FeedbackStatus? status,
        DateTime? from,
        DateTime? to,
        string? modulo,
        int? nota,
        int? notaMin,
        int take,
        CancellationToken ct)
    {
        var items = await _feedbacks.ListAdminAsync(
            usuarioId, status, from, to, modulo, nota, notaMin, take, ct);
        return items.Select(item => ToConsoleResponse(item)).ToList();
    }

    public async Task<IReadOnlyList<ConsoleFeedbackUsuarioOption>> ListAdminUsuariosAsync(CancellationToken ct)
    {
        var rows = await _feedbacks.ListAdminUsuariosAsync(ct);
        return rows.Select(r => new ConsoleFeedbackUsuarioOption(r.UsuarioId, r.UsuarioNome)).ToList();
    }

    public async Task<ConsoleFeedbackResponse?> GetAdminDetailAsync(
        Guid id,
        Guid adminId,
        string adminNome,
        CancellationToken ct)
    {
        var entity = await _feedbacks.GetAdminAsync(id, ct);
        if (entity is null)
            return null;

        // Cross-tenant write: ExecuteUpdate bypasses StampTenant (same pattern as family join).
        var when = DateTime.UtcNow;
        if (entity.Status == FeedbackStatus.Novo)
            entity = await _feedbacks.MarkReadAdminAsync(id, adminId, adminNome, when, ct) ?? entity;

        await _feedbacks.MarkUserMessagesReadAdminAsync(id, adminId, adminNome, when, ct);
        var messages = await _feedbacks.ListMessagesAdminAsync(id, ct);
        return ToConsoleResponse(entity, messages);
    }

    public async Task<ConsoleFeedbackResponse?> ReplyAdminAsync(
        Guid id,
        Guid adminId,
        string adminNome,
        ReplyFeedbackRequest request,
        CancellationToken ct)
    {
        var resposta = (request.Resposta ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(resposta))
            throw new ValidationException("resposta", "Resposta é obrigatória.");
        if (resposta.Length > 2000)
            throw new ValidationException("resposta", "Resposta deve ter no máximo 2000 caracteres.");

        var entity = await _feedbacks.ReplyAdminAsync(id, adminId, adminNome, resposta, DateTime.UtcNow, ct);
        if (entity is null)
            return null;
        await NotifyReplyAsync(entity, resposta, ct);
        var messages = await _feedbacks.ListMessagesAdminAsync(id, ct);
        return ToConsoleResponse(entity, messages);
    }

    private async Task NotifyReplyAsync(UserFeedback feedback, string resposta, CancellationToken ct)
    {
        if (_email is null && _push is null)
            return;

        var user = await _users.FindActiveByIdAsync(feedback.UsuarioId, ct);
        if (user is null)
            return;

        var route = $"/feedbacks?aberto={feedback.Id}";
        var link = $"{PublicWebBase()}/app{route}";
        if (_email is not null && user.EmailsEnabled && !string.IsNullOrWhiteSpace(user.Email))
        {
            try
            {
                var mail = ConoraEmailCatalog.FeedbackReply(user.Name, feedback.Modulo, resposta, link);
                await _email.SendAsync(user.Email, mail.Subject, mail.Content, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger?.LogWarning(ex, "Feedback reply e-mail failed for {UserId}.", user.Id);
            }
        }

        if (_push is null)
            return;

        try
        {
            await _push.SendAsync(
                new SendPushRequest(
                    "Resposta do Conora",
                    $"Você recebeu um retorno sobre {feedback.Modulo}.",
                    new Dictionary<string, string>
                    {
                        ["type"] = "feedback_reply",
                        ["route"] = route
                    },
                    [user.Id]),
                ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger?.LogWarning(ex, "Feedback reply push failed for {UserId}.", user.Id);
        }
    }

    private async Task NotifySlackAsync(UserFeedback feedback, CancellationToken ct)
    {
        if (_slack is null)
            return;
        try
        {
            var when = feedback.CreatedAt == default ? DateTime.UtcNow : feedback.CreatedAt;
            await _slack.NotifyNewFeedbackAsync(
                new SlackFeedbackNotice(
                    feedback.UsuarioNome,
                    when,
                    feedback.Modulo,
                    feedback.Rota,
                    feedback.Contexto,
                    feedback.Comentario,
                    FeedbackOpenUrl(feedback.Id)),
                ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger?.LogWarning(ex, "Slack notice failed for feedback {FeedbackId}.", feedback.Id);
        }
    }

    private string FeedbackOpenUrl(Guid id)
    {
        var env = _config?["ASPNETCORE_ENVIRONMENT"];
        if (string.IsNullOrWhiteSpace(env))
            env = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
        var origin = string.Equals(env, "Development", StringComparison.OrdinalIgnoreCase)
            ? "http://localhost:5175"
            : PublicWebBase();
        return $"{origin}/app/console/feedback/{id}";
    }

    private string PublicWebBase()
    {
        var configured = _config?["App:PublicWebUrl"];
        if (!string.IsNullOrWhiteSpace(configured))
            return configured.TrimEnd('/');
        var cors = _config?["Cors:Origins:0"];
        if (!string.IsNullOrWhiteSpace(cors))
            return cors.TrimEnd('/');
        return "https://conora.com.br";
    }

    private Guid RequireUserId()
        => _tenant.UsuarioId ?? throw new UnauthorizedAccessException("Usuário não autenticado.");

    private static FeedbackResponse ToResponse(UserFeedback f) => new(
        f.Id,
        f.UsuarioId,
        f.UsuarioNome,
        f.Modulo,
        f.Rota,
        f.Plataforma,
        f.Nota,
        f.Comentario,
        f.CreatedAt,
        f.Resposta,
        f.RespondidoEm,
        f.RespostaLidaEm,
        f.Status,
        ToMessages(f.UsuarioId, f.Messages));

    private static ConsoleFeedbackResponse ToConsoleResponse(
        UserFeedback f,
        IReadOnlyList<UserFeedbackMessage>? messages = null) => new(
        f.Id,
        f.UsuarioId,
        f.UsuarioNome,
        f.Modulo,
        f.Rota,
        f.Plataforma,
        f.Nota,
        f.Comentario,
        f.CreatedAt,
        f.Status,
        f.LidoPorUsuarioId,
        f.LidoPorUsuarioNome,
        f.LidoEm,
        f.Resposta,
        f.RespondidoPorUsuarioId,
        f.RespondidoPorUsuarioNome,
        f.RespondidoEm,
        f.Contexto,
        ToConsoleMessages(messages ?? f.Messages));

    private static IReadOnlyList<FeedbackMessageResponse> ToConsoleMessages(
        IEnumerable<UserFeedbackMessage>? messages)
        => (messages ?? [])
            .Where(m => m.DeletedAt is null)
            .OrderBy(m => m.CreatedAt)
            .ThenBy(m => m.Autor)
            .Select(m => new FeedbackMessageResponse(
                m.Id,
                m.Autor,
                m.AutorNome,
                m.Texto,
                m.CreatedAt == default ? DateTime.UtcNow : m.CreatedAt,
                m.RatingFrom(m.UsuarioId),
                m.LidaEm,
                m.LidoPorUsuarioNome))
            .ToList();

    private static IReadOnlyList<FeedbackMessageResponse> ToMessages(
        Guid ownerId,
        IEnumerable<UserFeedbackMessage>? messages)
        => (messages ?? [])
            .Where(m => m.DeletedAt is null)
            .OrderBy(m => m.CreatedAt)
            .ThenBy(m => m.Autor)
            .Select(m => new FeedbackMessageResponse(
                m.Id,
                m.Autor,
                m.AutorNome,
                m.Texto,
                m.CreatedAt == default ? DateTime.UtcNow : m.CreatedAt,
                m.RatingFrom(ownerId),
                m.LidaEm,
                m.LidoPorUsuarioNome))
            .ToList();
}
