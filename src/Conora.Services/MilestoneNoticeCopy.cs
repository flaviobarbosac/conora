using Conora.Domain.Catalog;

namespace Conora.Services;

/// <summary>
/// Texts that celebrate a granted milestone. The gain is always the user's: no ages, no guilt.
/// </summary>
public static class MilestoneNoticeCopy
{
    public const string Route = "/marcos";

    /// <summary>Notices go out from 08:00 to 20:59 in Brazil; milestones granted at night wait for the morning.</summary>
    public const int SendFromHour = 8;
    public const int SendUntilHour = 21;

    private static readonly string[] Ordinals = ["1º", "2º", "3º", "4º", "5º", "6º", "7º"];

    public static bool InSendWindow(DateTime brazilLocal)
        => brazilLocal.Hour >= SendFromHour && brazilLocal.Hour < SendUntilHour;

    /// <summary>Position of the milestone in the journey (1-based), or 0 when unknown.</summary>
    public static int Position(string key)
    {
        for (var i = 0; i < MilestoneCatalog.Ordered.Count; i++)
        {
            if (string.Equals(MilestoneCatalog.Ordered[i].Key, key, StringComparison.Ordinal))
                return i + 1;
        }

        return 0;
    }

    public static string Ordinal(int position)
        => position >= 1 && position <= Ordinals.Length ? Ordinals[position - 1] : $"{position}º";

    /// <summary>"O 2º marco é seu".</summary>
    public static string Headline(MilestoneDefinition milestone)
        => $"O {Ordinal(Position(milestone.Key))} marco é seu";

    /// <summary>What the person achieved, in their own terms.</summary>
    public static string Achievement(MilestoneDefinition milestone) => milestone.Key switch
    {
        "budget-half-filled" => "Você montou o seu primeiro orçamento. Agora cada categoria tem um teto, e o Conora consegue te avisar quando alguma apertar.",
        "first-month-closed" => "Você fechou o seu primeiro mês. Agora dá para comparar o previsto com o realizado e ajustar o próximo.",
        "three-months-in-budget" => "Três meses seguidos dentro do orçamento. Isso já é hábito, e é seu.",
        "payment-on-time" => "Um mês inteiro com as contas pagas em dia. Sem juros e sem susto.",
        "reserve-started" => "Você começou a sua reserva de emergência. Cada mês guardado já é um mês a mais de tranquilidade.",
        "reserve-complete" => "Você completou a sua reserva. Agora o imprevisto não manda em você.",
        "project-progress" => "Você fez o primeiro aporte no seu projeto de vida. O sonho saiu do papel.",
        _ => $"Você conquistou o marco {milestone.Title}.",
    };

    /// <summary>Next milestone in the journey, or null when the journey is complete.</summary>
    public static MilestoneDefinition? Next(MilestoneDefinition milestone)
    {
        var position = Position(milestone.Key);
        return position >= 1 && position < MilestoneCatalog.Ordered.Count
            ? MilestoneCatalog.Ordered[position]
            : null;
    }

    public static string PushTitle(MilestoneDefinition highest, int count)
        => count > 1 ? $"{count} marcos novos são seus" : Headline(highest);

    public static string PushBody(MilestoneDefinition highest, int count)
        => count > 1
            ? $"O último foi {highest.Title}. Veja as suas conquistas."
            : $"{highest.Title}. Veja a sua conquista.";
}
