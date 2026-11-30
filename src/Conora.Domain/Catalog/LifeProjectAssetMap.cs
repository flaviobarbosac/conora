namespace Conora.Domain.Catalog;

/// <summary>
/// Asset account that receives a life-project payment. Never CDB.
/// </summary>
public static class LifeProjectAssetMap
{
    public const string NeverCode = "ASSET_CDB";

    public static string ForProjectCode(string? projectCode) => projectCode switch
    {
        "LIFE_CAR" or "LIFE_CAR_BUY" => "ASSET_CAR",
        "LIFE_HOME_BUY" or "LIFE_DOWNPAY" or "LIFE_RENOV" or "LIFE_SMALL_RENOV" or "LIFE_REAL_ESTATE" => "ASSET_HOME",
        "LIFE_RENTAL_PROPERTY" => "ASSET_RENTAL",
        "LIFE_RETIRE" or "LIFE_FI" or "LIFE_WEALTH" => "ASSET_PENSION",
        "LIFE_BUSINESS" => "ASSET_EQUITY",
        "LIFE_RESERVE" or "LIFE_ANNUAL" => "ASSET_SAVINGS",
        _ => "ASSET_GOODS_OTHER",
    };
}
