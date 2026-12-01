using Conora.Domain.Catalog;
using Conora.Domain.Entities;
using Conora.Domain.Enums;
using Conora.Services;
using Conora.Services.Contracts;
using Xunit;

namespace Conora.UnitTests;

public class FamilyCloseGapTests
{
    [Fact]
    public void Account_paid_by_the_other_member_is_not_left_open()
    {
        var ownerSchool = SystemAccount("ESS_EDU", "Escola");
        var memberSchool = SystemAccount("ESS_EDU", "Escola");
        var ownerMarket = SystemAccount("ESS_MARKET", "Supermercado");
        var memberMarket = SystemAccount("ESS_MARKET", "Supermercado");

        var ownerChart = new Dictionary<Guid, CategoryResponse>
        {
            [ownerSchool.Id] = Response(ownerSchool),
            [ownerMarket.Id] = Response(ownerMarket)
        };
        var memberActuals = new Dictionary<Guid, decimal>
        {
            [memberSchool.Id] = 1_200m,
            [ownerMarket.Id] = 341.20m,
            [memberMarket.Id] = 860.90m
        };
        var remotes = new Dictionary<Guid, Category>
        {
            [memberSchool.Id] = memberSchool,
            [memberMarket.Id] = memberMarket
        };

        var folded = BudgetService.FoldOntoChart(memberActuals, ownerChart, remotes);
        var budgetId = Guid.NewGuid();
        var lines = new[]
        {
            BudgetLine.Create(budgetId, ownerSchool.Id, 1_200m),
            BudgetLine.Create(budgetId, ownerMarket.Id, 1_300m)
        };
        var categories = new Dictionary<Guid, Category>
        {
            [ownerSchool.Id] = ownerSchool,
            [ownerMarket.Id] = ownerMarket
        };

        var gaps = PendingDebtService.SelectOpenGaps(lines, categories, folded, new HashSet<Guid>());

        Assert.DoesNotContain(gaps, gap => gap.CategoryId == ownerSchool.Id);
        var market = Assert.Single(gaps);
        Assert.Equal(ownerMarket.Id, market.CategoryId);
        Assert.Equal(1_202.10m, market.ActualAmount);
        Assert.Equal(97.90m, market.OpenAmount);
    }

    private static Category SystemAccount(string code, string name) =>
        Category.CreateSystem(
            new SystemCategoryDefinition(code, name, CategoryLevel.Analytical, CategorySection.Essential, null, 0),
            null);

    private static CategoryResponse Response(Category category) =>
        new(
            category.Id,
            category.ParentId,
            category.Name,
            category.Code,
            category.DisplayNumber,
            category.Level,
            category.Section,
            category.IsSystem,
            category.IsActive,
            category.SortOrder,
            category.AcceptsPosting,
            category.SharingScope);
}
