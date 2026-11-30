using Conora.Domain.Enums;
using Conora.Services;
using Conora.Services.Contracts;
using Xunit;

namespace Conora.UnitTests;

public class BudgetAttentionCopyTests
{
    [Fact]
    public void Message_matches_the_bell_attention_tone()
    {
        Assert.Equal("conta Aluguel: 80% usado. Atenção.", BudgetAttentionCopy.Message("Aluguel", 80m));
        Assert.Equal("conta Aluguel: 80,5% usado. Atenção.", BudgetAttentionCopy.Message("Aluguel", 80.5m));
    }

    [Fact]
    public void Route_opens_the_attention_list()
    {
        Assert.Equal("/atencao?competenceYm=2026-11", BudgetAttentionCopy.Route("2026-11"));
    }

    [Theory]
    [InlineData("Attention", true)]
    [InlineData("Limit", true)]
    [InlineData("Exceeded", true)]
    [InlineData("Ok", false)]
    public void Counts_categories_at_or_past_the_configured_percent(string status, bool counts)
    {
        var line = Line(status, CategorySection.Essential, 80m);
        Assert.Equal(counts, BudgetAttentionCopy.Counts(line));
    }

    [Fact]
    public void Extra_income_does_not_count()
    {
        Assert.False(BudgetAttentionCopy.Counts(Line("Exceeded", CategorySection.Income, null)));
    }

    private static BudgetLineResponse Line(string status, CategorySection section, decimal? percent)
        => new(
            Guid.NewGuid(),
            "Aluguel",
            null,
            "Habitação",
            section,
            CategoryLevel.Analytical,
            100m,
            80m,
            20m,
            percent,
            status,
            IsGroup: false);
}
