namespace Conora.Domain.Services;

/// <summary>
/// Saldo do mês = saldo inicial + renda recebida − descontos − dívidas − projetos − essencial − social.
/// Matches Saldo inicial + Renda − Total de despesas on the Raio-X hero.
/// </summary>
public static class MonthBalance
{
    public static decimal FromReceived(
        decimal receivedIncome,
        decimal discount,
        decimal debt,
        decimal life,
        decimal essential,
        decimal social,
        decimal openingBalance = 0m)
        => openingBalance + receivedIncome - discount - debt - life - essential - social;

    /// <summary>Gastável = saldo inicial + renda recebida − descontos (may be negative).</summary>
    public static decimal Spendable(
        decimal receivedIncome,
        decimal discount,
        decimal openingBalance = 0m)
        => openingBalance + receivedIncome - discount;
}
