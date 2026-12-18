namespace Conora.Services;

/// <summary>The five onboarding steps, in wizard order. Labels match the screen.</summary>
public static class OnboardingPhases
{
    public const int MaxErrorLength = 500;

    private static readonly Dictionary<string, string> Labels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["video"] = "Vídeo boas-vindas",
        ["profile"] = "Seus dados",
        ["diagnosis"] = "Diagnóstico",
        ["instructions"] = "Instruções iniciais",
        ["notifications"] = "Avisos no celular",
    };

    public static bool TryLabel(string? phase, out string label)
    {
        label = "";
        if (string.IsNullOrWhiteSpace(phase))
            return false;
        return Labels.TryGetValue(phase.Trim(), out label!);
    }

    public static string NormalizeError(string? error)
    {
        if (string.IsNullOrWhiteSpace(error))
            return "";
        var text = error.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return text.Length <= MaxErrorLength ? text : text[..MaxErrorLength];
    }
}
