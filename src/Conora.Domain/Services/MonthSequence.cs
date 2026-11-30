namespace Conora.Domain.Services;

/// <summary>
/// Each month opens at zero. A later month inherits only the effect of changes
/// made to earlier months (current own-result minus the anchored result).
/// </summary>
public static class MonthSequence
{
    public const decimal Opening = 0m;

    public static decimal EffectBefore(
        string competenceYm,
        IReadOnlyDictionary<string, decimal> ownResults,
        IReadOnlyDictionary<string, decimal> anchors)
    {
        decimal effect = 0;
        foreach (var (ym, own) in ownResults)
        {
            if (string.CompareOrdinal(ym, competenceYm) >= 0)
                continue;

            var baseline = anchors.TryGetValue(ym, out var anchored) ? anchored : 0m;
            effect += own - baseline;
        }

        return effect;
    }

    public static decimal Balance(decimal ownResult, decimal effect)
        => Opening + ownResult + effect;
}
