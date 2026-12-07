namespace Conora.Domain.Services;

/// <summary>
/// Saldo do mês = renda recebida − descontos − dívidas − projetos − essencial − social.
/// Matches Renda − Total de despesas on the Raio-X hero.
/// </summary>
public static class MonthBalance
{
    public static decimal FromReceived(
        decimal receivedIncome,
        decimal discount,
        decimal debt,
        decimal life,
        decimal essential,
        decimal social)
        => receivedIncome - discount - debt - life - essential - social;
}
