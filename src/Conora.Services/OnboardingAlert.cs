namespace Conora.Services;

/// <summary>
/// Slack follows the failure log only. A row posts when it is an engineering defect
/// on an open onboarding. Banal, expected and no-impact rows do not.
/// </summary>
public static class OnboardingAlert
{
    public static bool ShouldPost(int statusCode, string? title)
        => HealthFailure.NeedsEngineeringCorrection(statusCode, title);
}
