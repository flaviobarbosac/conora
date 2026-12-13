using Conora.Services;
using Xunit;

namespace Conora.UnitTests;

public class BillsDueTodayCopyTests
{
    [Fact]
    public void Body_names_one_or_many_accounts()
    {
        Assert.Equal(
            "A conta de Aluguel vence depois de amanhã. Já está separada?",
            BillsDueTodayCopy.Body(["Aluguel"]));
        Assert.Equal(
            "Contas vencendo depois de amanhã: Aluguel, Luz. Já estão separadas?",
            BillsDueTodayCopy.Body(["Aluguel", "Luz"]));
    }

    [Fact]
    public void Route_opens_the_budget()
    {
        Assert.Equal("/orcamento?competenceYm=2026-11", BillsDueTodayCopy.Route("2026-11"));
    }

    [Theory]
    [InlineData(2026, 2, 28, "2026-02-26", true)]  // due 28 Feb, today 26 → 2 days ahead
    [InlineData(2026, 2, 28, "2026-02-27", false)]
    [InlineData(2026, 11, 30, "2026-11-28", true)]
    [InlineData(2026, 11, 30, "2026-11-29", false)]
    public void Due_in_two_days(int year, int month, int expenseDay, string todayIso, bool due)
    {
        var today = DateTime.Parse(todayIso);
        Assert.Equal(due, BillsDueTodayCopy.IsDueInTwoDays(year, month, expenseDay, today));
    }

    [Fact]
    public void Send_window_starts_at_eight_in_brazil()
    {
        var before = BillsDueTodayCopy.BrazilLocal(new DateTime(2026, 11, 30, 10, 59, 0, DateTimeKind.Utc));
        var at = BillsDueTodayCopy.BrazilLocal(new DateTime(2026, 11, 30, 11, 0, 0, DateTimeKind.Utc));
        Assert.False(BillsDueTodayCopy.InSendWindow(before));
        Assert.True(BillsDueTodayCopy.InSendWindow(at));
        Assert.Equal(30, at.Day);
    }
}
