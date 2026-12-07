using System.Globalization;
using Conora.Domain.Services;

namespace Conora.Services;

/// <summary>
/// One sentence about how far the month sits from the budget ceiling, plus reserve cover.
/// </summary>
public static class MonthValueReturn
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>
    /// Builds the delivery phrase. Null when quiet, or when there is no planned ceiling.
    /// </summary>
    public static string? Build(
        string competenceYm,
        bool isClosed,
        decimal plannedExpense,
        decimal actualExpense,
        decimal monthsCovered,
        bool quietMode)
    {
        if (quietMode)
            return null;
        if (plannedExpense <= 0)
            return null;

        var gap = decimal.Round(Math.Abs(plannedExpense - actualExpense), 2);
        var within = actualExpense <= plannedExpense;
        var money = gap.ToString("C", PtBr);
        var reserve = FormatReserve(monthsCovered);

        if (isClosed)
        {
            var month = MonthLabel(competenceYm);
            var head = within
                ? $"{month} está fechado. Ficou {money} dentro do teto."
                : $"{month} está fechado. Passou {money} do teto.";
            return $"{head} {reserve} Teto e reserva deste mês não podem ser alterados.";
        }

        var openHead = within
            ? $"Neste mês ainda cabe {money} no teto de gastos."
            : $"Neste mês já passou {money} do teto de gastos.";
        return $"{openHead} {reserve}";
    }

    internal static string FormatReserve(decimal monthsCovered)
    {
        var rounded = decimal.Round(monthsCovered, 1);
        var unit = rounded == 1m ? "mês" : "meses";
        return $"A reserva paga {rounded.ToString("0.#", PtBr)} {unit} de gastos essenciais.";
    }

    internal static string MonthLabel(string competenceYm)
    {
        var date = DateTime.ParseExact(competenceYm + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var name = date.ToString("MMMM", PtBr);
        return char.ToUpper(name[0], PtBr) + name[1..];
    }

    /// <summary>How much is still inside the ceiling (positive) or how much went over (negative when over).</summary>
    public static decimal CeilingDelta(decimal plannedExpense, decimal actualExpense)
        => decimal.Round(plannedExpense - actualExpense, 2);
}
