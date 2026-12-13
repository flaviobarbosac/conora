using Conora.Domain.Entities;
using Xunit;

namespace Conora.UnitTests;

public class WhatsAppInboundWindowTests
{
    [Fact]
    public void Open_window_lasts_twenty_four_hours()
    {
        var at = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);
        var row = WhatsAppInboundWindow.Open(Guid.CreateVersion7(), "+5527999999999", at);

        Assert.Equal(at, row.ReceivedAtUtc);
        Assert.Equal(at.AddHours(24), row.ExpiresAtUtc);
        Assert.True(row.IsOpen(at.AddHours(23)));
        Assert.False(row.IsOpen(at.AddHours(24)));
    }

    [Fact]
    public void Touch_extends_the_window()
    {
        var first = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);
        var row = WhatsAppInboundWindow.Open(Guid.CreateVersion7(), "+5527111111111", first);

        var later = first.AddHours(2);
        row.Touch("+5527222222222", later);

        Assert.Equal("+5527222222222", row.PhoneE164);
        Assert.Equal(later, row.ReceivedAtUtc);
        Assert.Equal(later.AddHours(24), row.ExpiresAtUtc);
    }
}
