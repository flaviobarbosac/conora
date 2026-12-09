namespace Conora.Domain.Entities;

/// <summary>Satisfaction note (1–5) a person gives to one support reply.</summary>
public class UserFeedbackMessageRating : ModelBase, ITenantOwned
{
    public Guid UsuarioId { get; set; }
    public Guid MessageId { get; private set; }
    public int Nota { get; private set; }

    private UserFeedbackMessageRating()
    {
    }

    public static UserFeedbackMessageRating Create(Guid messageId, Guid usuarioId, int nota) => new()
    {
        MessageId = messageId,
        UsuarioId = usuarioId,
        Nota = nota
    };

    public void SetNota(int nota)
    {
        Nota = nota;
        Version += 1;
    }
}
