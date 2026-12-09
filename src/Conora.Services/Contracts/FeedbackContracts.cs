using Conora.Domain.Enums;

namespace Conora.Services.Contracts;

public sealed record CreateFeedbackRequest(
    string Modulo,
    string? Rota,
    string? Plataforma,
    int Nota,
    string Comentario,
    string? Contexto = null);

public sealed record ReplyFeedbackRequest(string Resposta);

public sealed record PostFeedbackMessageRequest(string Texto);

public sealed record RateFeedbackMessageRequest(int Nota);

public sealed record FeedbackMessageResponse(
    Guid Id,
    FeedbackAuthor Autor,
    string AutorNome,
    string Texto,
    DateTime CreatedAt,
    int? NotaSatisfacao,
    DateTime? LidaEm = null,
    string? LidoPorUsuarioNome = null);

public sealed record FeedbackResponse(
    Guid Id,
    Guid UsuarioId,
    string UsuarioNome,
    string Modulo,
    string? Rota,
    string Plataforma,
    int Nota,
    string Comentario,
    DateTime CreatedAt,
    string? Resposta,
    DateTime? RespondidoEm,
    DateTime? RespostaLidaEm,
    FeedbackStatus Status,
    IReadOnlyList<FeedbackMessageResponse> Mensagens);

public sealed record ConsoleFeedbackResponse(
    Guid Id,
    Guid UsuarioId,
    string UsuarioNome,
    string Modulo,
    string? Rota,
    string Plataforma,
    int Nota,
    string Comentario,
    DateTime CreatedAt,
    FeedbackStatus Status,
    Guid? LidoPorUsuarioId,
    string? LidoPorUsuarioNome,
    DateTime? LidoEm,
    string? Resposta,
    Guid? RespondidoPorUsuarioId,
    string? RespondidoPorUsuarioNome,
    DateTime? RespondidoEm,
    string? Contexto,
    IReadOnlyList<FeedbackMessageResponse> Mensagens);

public sealed record ConsoleFeedbackUsuarioOption(Guid UsuarioId, string UsuarioNome);
