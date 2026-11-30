using Conora.Domain.Catalog;
using Xunit;

namespace Conora.UnitTests;

public class LifeProjectAssetMapTests
{
    [Theory]
    [InlineData("LIFE_CAR", "ASSET_CAR")]
    [InlineData("LIFE_CAR_BUY", "ASSET_CAR")]
    [InlineData("LIFE_HOME_BUY", "ASSET_HOME")]
    [InlineData("LIFE_RENTAL_PROPERTY", "ASSET_RENTAL")]
    [InlineData("LIFE_RETIRE", "ASSET_PENSION")]
    [InlineData("LIFE_BUSINESS", "ASSET_EQUITY")]
    [InlineData("LIFE_RESERVE", "ASSET_SAVINGS")]
    [InlineData("LIFE_TRIP", "ASSET_GOODS_OTHER")]
    [InlineData(null, "ASSET_GOODS_OTHER")]
    public void Maps_the_project_to_an_asset_account(string? projectCode, string assetCode)
    {
        var mapped = LifeProjectAssetMap.ForProjectCode(projectCode);
        Assert.Equal(assetCode, mapped);
        Assert.NotEqual(LifeProjectAssetMap.NeverCode, mapped);
    }
}
