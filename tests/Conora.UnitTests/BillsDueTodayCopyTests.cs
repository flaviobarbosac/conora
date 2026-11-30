using Conora.Services;
using Xunit;

namespace Conora.UnitTests;

public class BillsDueTodayCopyTests
{
    [Fact]
    public void Body_lists_the_names()
    {
        Assert.Equal("Aluguel, Luz, Internet", BillsDueTodayCopy.Body(["Aluguel", "Luz", "Internet"]));
    }

    [Fact]
    public void Route_opens_the_month_xray()
    {
        Assert.Equal("/raio-x?competenceYm=2026-11", BillsDueTodayCopy.Route("2026-11"));
    }

    [Theory]
    [InlineData(2026, 2, 31, 28, true)]
    [InlineData(2026, 3, 31, 30, false)]
    [InlineData(2026, 3, 31, 31, true)]
    [InlineData(2026, 11, 30, 30, true)]
    [InlineData(2026, 11, 30, 29, false)]
    public void Due_day_matches_today_and_clamps_to_the_month_end(
        int year, int month, int expenseDay, int today, bool due)
    {
        Assert.Equal(due, BillsDueTodayCopy.IsDueOn(year, month, expenseDay, today));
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
