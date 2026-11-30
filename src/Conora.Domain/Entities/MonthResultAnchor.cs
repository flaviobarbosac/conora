using Conora.Domain.Enums;
using Conora.Domain.Services;

namespace Conora.Domain.Entities;

/// <summary>
/// Frozen own-result of a month. Later edits propagate as an effect; the opening of each month stays zero.
/// </summary>
public class MonthResultAnchor : ModelBase, ITenantOwned
{
    public Guid UsuarioId { get; set; }
    public string CompetenceYm { get; private set; } = default!;
    public SharingScope Scope { get; private set; }
    public decimal Amount { get; private set; }

    private MonthResultAnchor()
    {
    }

    public static MonthResultAnchor Create(string competenceYm, SharingScope scope, decimal amount)
        => new()
        {
            CompetenceYm = Competence.Require(competenceYm),
            Scope = scope,
            Amount = decimal.Round(amount, 2)
        };
}
