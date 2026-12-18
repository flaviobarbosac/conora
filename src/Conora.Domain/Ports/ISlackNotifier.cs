namespace Conora.Domain.Ports;

public sealed record SlackFeedbackNotice(
    string UserName,
    DateTime CreatedAtUtc,
    string Module,
    string? Route,
    string? Context,
    string Text,
    string? OpenUrl = null);

/// <summary>Onboarding stopped. Posted only to Slack. Nothing is returned for the screen.</summary>
public sealed record SlackOnboardingNotice(string UserName, string Phase, string Error);

public interface ISlackNotifier
{
    bool IsConfigured { get; }

    /// <summary>Posts to the Conora Slack channel. Returns false when the webhook URL is empty or Slack rejects the post.</summary>
    Task<bool> NotifyNewFeedbackAsync(SlackFeedbackNotice notice, CancellationToken ct);

    /// <summary>Posts to the same Conora channel. Returns false when the webhook URL is empty or Slack rejects the post.</summary>
    Task<bool> NotifyOnboardingIssueAsync(SlackOnboardingNotice notice, CancellationToken ct);
}
