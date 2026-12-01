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

        Assert.Equal("Novembro ficou R$ 880,00 dentro do teto. A reserva cobre 1,8 meses.", text);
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

        Assert.Equal("Novembro passou R$ 400,00 do teto. A reserva cobre 1 mês.", text);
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
        Assert.Equal("Neste mês, R$ 300,00 ainda dentro do teto. A reserva cobre 2 meses.", within);

        var over = MonthValueReturn.Build(
            "2026-12",
            isClosed: false,
            plannedExpense: 1_000m,
            actualExpense: 1_150m,
            monthsCovered: 2m,
            quietMode: false);
        Assert.Equal("Neste mês, já passou R$ 150,00. A reserva cobre 2 meses.", over);
    }

    [Fact]
    public void Quiet_or_zero_plan_returns_null()
    {
        Assert.Null(MonthValueReturn.Build("2026-11", true, 1_000m, 500m, 1m, quietMode: true));
        Assert.Null(MonthValueReturn.Build("2026-11", true, 0m, 0m, 1m, quietMode: false));
    }
}
