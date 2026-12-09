using Conora.Domain.Enums;

namespace Conora.Domain.Entities;

/// <summary>Product feedback from a signed-in user (stars + comment), with optional console reply.</summary>
public class UserFeedback : ModelBase, ITenantOwned
{
    public Guid UsuarioId { get; set; }
    public string UsuarioNome { get; private set; } = default!;
    public string Modulo { get; private set; } = default!;
    public string? Rota { get; private set; }
    /// <summary>Client platform: Web, iOS or Android.</summary>
    public string Plataforma { get; private set; } = "Web";
    public int Nota { get; private set; }
    public string Comentario { get; private set; } = default!;
    /// <summary>Screen the person was on. Visible to support only.</summary>
    public string? Contexto { get; private set; }
    public FeedbackStatus Status { get; private set; } = FeedbackStatus.Novo;
    public List<UserFeedbackMessage> Messages { get; private set; } = [];

    public Guid? LidoPorUsuarioId { get; private set; }
    public string? LidoPorUsuarioNome { get; private set; }
    public DateTime? LidoEm { get; private set; }

    public string? Resposta { get; private set; }
    public Guid? RespondidoPorUsuarioId { get; private set; }
    public string? RespondidoPorUsuarioNome { get; private set; }
    public DateTime? RespondidoEm { get; private set; }
    public DateTime? RespostaLidaEm { get; private set; }

    private UserFeedback()
    {
    }

    public static UserFeedback Create(
        Guid usuarioId,
        string usuarioNome,
        string modulo,
        string? rota,
        string plataforma,
        int nota,
        string comentario) => new()
    {
        UsuarioId = usuarioId,
        UsuarioNome = usuarioNome.Trim(),
        Modulo = modulo.Trim(),
        Rota = string.IsNullOrWhiteSpace(rota) ? null : rota.Trim(),
        Plataforma = NormalizePlataforma(plataforma),
        Nota = nota,
        Comentario = comentario.Trim(),
        Status = FeedbackStatus.Novo
    };

    public void SetContexto(string? contexto)
    {
        var value = string.IsNullOrWhiteSpace(contexto) ? null : contexto.Trim();
        Contexto = value is { Length: > 2000 } ? value[..2000] : value;
    }

    public UserFeedbackMessage AddUserMessage(string texto, DateTime when)
    {
        var message = UserFeedbackMessage.Create(
            Id, UsuarioId, FeedbackAuthor.Usuario, UsuarioId, UsuarioNome, texto, when);
        Messages.Add(message);
        if (Messages.Any(m => m.Autor == FeedbackAuthor.Suporte))
            Status = FeedbackStatus.Lido;
        Version += 1;
        return message;
    }

    private static string NormalizePlataforma(string? plataforma)
    {
        var value = (plataforma ?? string.Empty).Trim();
        if (string.Equals(value, "iOS", StringComparison.OrdinalIgnoreCase))
            return "iOS";
        if (string.Equals(value, "Android", StringComparison.OrdinalIgnoreCase))
            return "Android";
        return "Web";
    }

    public void MarkReadByAdmin(Guid adminId, string adminNome, DateTime when)
    {
        if (Status != FeedbackStatus.Novo)
            return;
        Status = FeedbackStatus.Lido;
        LidoPorUsuarioId = adminId;
        LidoPorUsuarioNome = adminNome;
        LidoEm = when;
        Version += 1;
    }

    public void Reply(Guid adminId, string adminNome, string resposta, DateTime when)
    {
        if (Status == FeedbackStatus.Novo)
        {
            LidoPorUsuarioId = adminId;
            LidoPorUsuarioNome = adminNome;
            LidoEm = when;
        }

        Resposta = resposta.Trim();
        RespondidoPorUsuarioId = adminId;
        RespondidoPorUsuarioNome = adminNome;
        RespondidoEm = when;
        RespostaLidaEm = null;
        Status = FeedbackStatus.Respondido;
        Messages.Add(UserFeedbackMessage.Create(
            Id, UsuarioId, FeedbackAuthor.Suporte, adminId, adminNome, resposta, when));
        Version += 1;
    }

    public void MarkReplyRead(DateTime when)
    {
        var pending = Messages
            .Where(m => m.DeletedAt is null && m.Autor == FeedbackAuthor.Suporte && m.LidaEm is null)
            .ToList();
        if (pending.Count == 0 && (Resposta is null || RespostaLidaEm is not null))
            return;

        foreach (var message in pending)
            message.MarkReadBy(UsuarioId, UsuarioNome, when);
        if (Resposta is not null && RespostaLidaEm is null)
            RespostaLidaEm = when;
        Version += 1;
    }
}
