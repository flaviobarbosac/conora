using Conora.Domain.Services;
using Xunit;

namespace Conora.UnitTests;

public class MonthSequenceTests
{
    [Fact]
    public void Each_month_opens_at_zero_and_keeps_its_own_result_until_something_changes()
    {
        var own = new Dictionary<string, decimal>
        {
            ["2026-01"] = 1000m,
            ["2026-02"] = -200m,
            ["2026-03"] = 300m,
        };
        var anchors = new Dictionary<string, decimal>(own);

        Assert.Equal(0m, MonthSequence.Opening);
        Assert.Equal(0m, MonthSequence.EffectBefore("2026-03", own, anchors));
        Assert.Equal(300m, MonthSequence.Balance(300m, 0m));
        Assert.Equal(-200m, MonthSequence.Balance(-200m, MonthSequence.EffectBefore("2026-02", own, anchors)));
    }

    [Fact]
    public void A_change_in_March_moves_only_the_difference_into_later_months()
    {
        var anchors = new Dictionary<string, decimal>
        {
            ["2026-01"] = 1000m,
            ["2026-02"] = -200m,
            ["2026-03"] = 300m,
            ["2026-04"] = 50m,
        };
        var own = new Dictionary<string, decimal>(anchors) { ["2026-03"] = 450m };

        Assert.Equal(0m, MonthSequence.EffectBefore("2026-01", own, anchors));
        Assert.Equal(0m, MonthSequence.EffectBefore("2026-02", own, anchors));
        Assert.Equal(0m, MonthSequence.EffectBefore("2026-03", own, anchors));
        Assert.Equal(150m, MonthSequence.EffectBefore("2026-04", own, anchors));
        Assert.Equal(150m, MonthSequence.EffectBefore("2026-11", own, anchors));

        Assert.Equal(1000m, MonthSequence.Balance(own["2026-01"], MonthSequence.EffectBefore("2026-01", own, anchors)));
        Assert.Equal(-200m, MonthSequence.Balance(own["2026-02"], MonthSequence.EffectBefore("2026-02", own, anchors)));
        Assert.Equal(450m, MonthSequence.Balance(own["2026-03"], MonthSequence.EffectBefore("2026-03", own, anchors)));
        Assert.Equal(200m, MonthSequence.Balance(own["2026-04"], MonthSequence.EffectBefore("2026-04", own, anchors)));
    }

    [Fact]
    public void Registering_a_balance_after_the_anchor_propagates_the_whole_amount()
    {
        var anchors = new Dictionary<string, decimal> { ["2026-01"] = 100m };
        var own = new Dictionary<string, decimal>
        {
            ["2026-01"] = 100m,
            ["2026-03"] = 80m,
        };

        Assert.Equal(80m, MonthSequence.EffectBefore("2026-04", own, anchors));
        Assert.Equal(0m, MonthSequence.EffectBefore("2026-03", own, anchors));
    }
}
