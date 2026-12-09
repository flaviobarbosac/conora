using Conora.Domain.Enums;

namespace Conora.Domain.Entities;

/// <summary>One turn in a feedback thread. Owned by the feedback author's tenant.</summary>
public class UserFeedbackMessage : ModelBase, ITenantOwned
{
    public Guid UsuarioId { get; set; }
    public Guid UserFeedbackId { get; private set; }
    public FeedbackAuthor Autor { get; private set; }
    public string Texto { get; private set; } = default!;
    public Guid? AutorUsuarioId { get; private set; }
    public string AutorNome { get; private set; } = default!;
    public DateTime? LidaEm { get; private set; }
    public Guid? LidoPorUsuarioId { get; private set; }
    public string? LidoPorUsuarioNome { get; private set; }

    public List<UserFeedbackMessageRating> Ratings { get; private set; } = [];

    private UserFeedbackMessage()
    {
    }

    public static UserFeedbackMessage Create(
        Guid feedbackId,
        Guid ownerUsuarioId,
        FeedbackAuthor autor,
        Guid? autorUsuarioId,
        string autorNome,
        string texto,
        DateTime when) => new()
    {
        UserFeedbackId = feedbackId,
        UsuarioId = ownerUsuarioId,
        Autor = autor,
        AutorUsuarioId = autorUsuarioId,
        AutorNome = autorNome.Trim(),
        Texto = texto.Trim(),
        CreatedAt = when,
        UpdatedAt = when
    };

    public void MarkRead(DateTime when) => MarkReadBy(null, null, when);

    public void MarkReadBy(Guid? readerId, string? readerNome, DateTime when)
    {
        if (LidaEm is not null)
            return;
        LidaEm = when;
        LidoPorUsuarioId = readerId;
        LidoPorUsuarioNome = string.IsNullOrWhiteSpace(readerNome) ? null : readerNome.Trim();
        Version += 1;
    }

    public int? RatingFrom(Guid usuarioId)
        => Ratings.FirstOrDefault(r => r.UsuarioId == usuarioId && r.DeletedAt is null)?.Nota;

    public UserFeedbackMessageRating Rate(Guid usuarioId, int nota)
    {
        var existing = Ratings.FirstOrDefault(r => r.UsuarioId == usuarioId && r.DeletedAt is null);
        if (existing is null)
        {
            existing = UserFeedbackMessageRating.Create(Id, usuarioId, nota);
            Ratings.Add(existing);
            return existing;
        }

        existing.SetNota(nota);
        return existing;
    }
}
