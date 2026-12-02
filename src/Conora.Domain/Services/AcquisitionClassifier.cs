namespace Conora.Domain.Services;

/// <summary>
/// Maps Play Install Referrer / UTM / deep-link raw strings into a stable channel for the console.
/// </summary>
public static class AcquisitionClassifier
{
    public const string Meta = "meta";
    public const string Google = "google";
    public const string Youtube = "youtube";
    public const string Organic = "organic";
    public const string Unknown = "unknown";

    public static string Classify(string? raw)
    {
        var text = (raw ?? string.Empty).Trim().ToLowerInvariant();
        if (text.Length == 0)
            return Organic;

        // Play Store default (no paid campaign) before the broader "google-play" match.
        if (text.Contains("utm_source=google-play", StringComparison.Ordinal)
            && text.Contains("utm_medium=organic", StringComparison.Ordinal))
            return Organic;

        if (ContainsAny(text, "youtube", "yt.", "utm_source=yt", "utm_source=youtube"))
            return Youtube;

        if (ContainsAny(
                text,
                "facebook",
                "instagram",
                "fbclid",
                "utm_source=fb",
                "utm_source=ig",
                "utm_source=instagram",
                "utm_source=facebook",
                "utm_source=meta"))
            return Meta;

        if (ContainsAny(
                text,
                "gclid",
                "utm_source=google",
                "utm_source=adwords",
                "utm_source=googleads",
                "play-apps-feature"))
            return Google;

        if (ContainsAny(text, "utm_medium=organic", "utm_source=organic"))
            return Organic;

        return Unknown;
    }

    public static string TruncateDetail(string? raw, int max = 500)
    {
        var text = (raw ?? string.Empty).Trim();
        if (text.Length <= max)
            return text;
        return text[..max];
    }

    private static bool ContainsAny(string text, params string[] needles)
    {
        foreach (var needle in needles)
        {
            if (text.Contains(needle, StringComparison.Ordinal))
                return true;
        }

        return false;
    }
}
