namespace Conora.Services;

/// <summary>
/// Slack follows the audit log. A Saúde row posts when it is a 5xx.
/// A journey row posts when it is a stuck onboarding video.
/// Validation, password, access and closing the screen do not post.
/// </summary>
public static class OnboardingAlert
{
    public const string VideoStalled = "Vídeo travou";

    public static bool ShouldPost(int statusCode, string? title)
        => HealthFailure.NeedsEngineeringCorrection(statusCode, title);

    /// <summary>
    /// Journey audit action <c>Video:stall</c> or <c>Video:stall:{phase}</c>.
    /// Welcome clips map to the video step. Help videos have no phase and stay quiet.
    /// </summary>
    public static bool TryVideoStall(string? kind, out string phase, out string error)
    {
        phase = "";
        error = "";
        if (string.IsNullOrWhiteSpace(kind))
            return false;

        const string prefix = "Video:stall";
        if (!kind.StartsWith(prefix, StringComparison.Ordinal))
            return false;
        if (kind.Length > prefix.Length && kind[prefix.Length] != ':')
            return false;

        var key = kind.Length == prefix.Length ? "" : kind[(prefix.Length + 1)..].Trim();
        var phaseId = key switch
        {
            "welcome" or "welcome-catchup" or "video" => "video",
            "instructions" => "instructions",
            "profile" or "diagnosis" or "notifications" => key,
            _ => ""
        };
        if (!OnboardingPhases.TryLabel(phaseId, out phase))
            return false;

        error = VideoStalled;
        return true;
    }
}
