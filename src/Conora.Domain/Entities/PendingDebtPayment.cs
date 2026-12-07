using Conora.Domain.Exceptions;

namespace Conora.Domain.Entities;

/// <summary>
/// How much of one entry went against one pending debt.
/// Kept so deleting the entry can reverse exactly that amount.
/// </summary>
public class PendingDebtPayment : ModelBase, ITenantOwned
{
    public Guid UsuarioId { get; set; }
    public Guid EntryId { get; private set; }
    public Guid PendingDebtId { get; private set; }
    public decimal Amount { get; private set; }
    public DateTime PaidOn { get; private set; }

    private PendingDebtPayment()
    {
    }

    public static PendingDebtPayment Record(
        Guid entryId,
        Guid pendingDebtId,
        decimal amount,
        DateTime paidOn)
    {
        if (entryId == Guid.Empty)
            throw new ValidationException("entryId", "Informe o lançamento.");
        if (pendingDebtId == Guid.Empty)
            throw new ValidationException("pendingDebtId", "Informe a dívida.");
        if (amount <= 0)
            throw new ValidationException("amount", "Valor deve ser maior que zero.");

        return new PendingDebtPayment
        {
            EntryId = entryId,
            PendingDebtId = pendingDebtId,
            Amount = decimal.Round(amount, 2),
            PaidOn = paidOn
        };
    }
}
