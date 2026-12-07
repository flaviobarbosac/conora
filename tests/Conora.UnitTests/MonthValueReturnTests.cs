using Conora.Services;
using Xunit;

namespace Conora.UnitTests;

public class MonthValueReturnTests
{
    [Fact]
    public void Closed_within_shows_remaining_and_reserve()
    {
        var text = MonthValueReturn.Build(
            "2026-11",
            isClosed: true,
            plannedExpense: 5_000m,
            actualExpense: 4_120m,
            monthsCovered: 1.8m,
            quietMode: false);

        Assert.Equal(
            "Novembro está fechado. Ficou R$ 880,00 dentro do teto. A reserva paga 1,8 meses de gastos essenciais. Teto e reserva deste mês não podem ser alterados.",
            text);
    }

    [Fact]
    public void Closed_over_shows_overrun_and_reserve()
    {
        var text = MonthValueReturn.Build(
            "2026-11",
            isClosed: true,
            plannedExpense: 5_000m,
            actualExpense: 5_400m,
            monthsCovered: 1m,
            quietMode: false);

        Assert.Equal(
            "Novembro está fechado. Passou R$ 400,00 do teto. A reserva paga 1 mês de gastos essenciais. Teto e reserva deste mês não podem ser alterados.",
            text);
    }

    [Fact]
    public void Open_within_or_over_uses_neste_mes()
    {
        var within = MonthValueReturn.Build(
            "2026-12",
            isClosed: false,
            plannedExpense: 1_000m,
            actualExpense: 700m,
            monthsCovered: 2m,
            quietMode: false);
        Assert.Equal(
            "Neste mês ainda cabe R$ 300,00 no teto de gastos. A reserva paga 2 meses de gastos essenciais.",
            within);

        var over = MonthValueReturn.Build(
            "2026-12",
            isClosed: false,
            plannedExpense: 1_000m,
            actualExpense: 1_150m,
            monthsCovered: 2m,
            quietMode: false);
        Assert.Equal(
            "Neste mês já passou R$ 150,00 do teto de gastos. A reserva paga 2 meses de gastos essenciais.",
            over);
    }

    [Fact]
    public void Reserve_zero_still_shows_zero_months()
    {
        var text = MonthValueReturn.Build(
            "2026-12",
            isClosed: false,
            plannedExpense: 1_000m,
            actualExpense: 700m,
            monthsCovered: 0m,
            quietMode: false);

        Assert.Equal(
            "Neste mês ainda cabe R$ 300,00 no teto de gastos. A reserva paga 0 meses de gastos essenciais.",
            text);
    }

    [Fact]
    public void Quiet_or_zero_plan_returns_null()
    {
        Assert.Null(MonthValueReturn.Build("2026-11", true, 1_000m, 500m, 1m, quietMode: true));
        Assert.Null(MonthValueReturn.Build("2026-11", true, 0m, 0m, 1m, quietMode: false));
    }
}
