using Microsoft.Extensions.Configuration;

namespace Conora.Infrastructure.Email;

public static class EmailLayoutFactory
{
    public static EmailLayoutRenderer Create(IConfiguration configuration)
    {
        var web = PublicWebBase(configuration);
        var assetBase = configuration["Email:AssetBaseUrl"];
        if (string.IsNullOrWhiteSpace(assetBase))
            assetBase = $"{web}/app/brand";

        var brandName = configuration["Email:BrandName"];
        return new EmailLayoutRenderer(
            assetBase,
            string.IsNullOrWhiteSpace(brandName) ? "Conora" : brandName,
            $"{web}/app/ajuda");
    }

    public static string PublicWebBase(IConfiguration configuration)
    {
        var configured = configuration["App:PublicWebUrl"];
        if (!string.IsNullOrWhiteSpace(configured))
            return configured.TrimEnd('/');
        var cors = configuration["Cors:Origins:0"];
        if (!string.IsNullOrWhiteSpace(cors))
            return cors.TrimEnd('/');
        return "https://conora.com.br";
    }
}
