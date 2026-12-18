using System.Globalization;
using System.Text;

namespace Conora.Domain.Catalog;

/// <summary>
/// Category names are stored and shown without accents, so a later rewrite cannot put them back.
/// </summary>
public static class CategoryNames
{
    public static string Plain(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return string.Empty;

        var decomposed = name.Trim().Normalize(NormalizationForm.FormD);
        var plain = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
                plain.Append(character);
        }

        return plain.ToString().Normalize(NormalizationForm.FormC);
    }
}
