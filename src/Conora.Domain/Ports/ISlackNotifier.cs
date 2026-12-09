namespace Conora.Domain.Ports;

public sealed record SlackFeedbackNotice(
    string UserName,
    DateTime CreatedAtUtc,
    string Module,
    string? Route,
    string? Context,
    string Text,
    string? OpenUrl = null);

public interface ISlackNotifier
{
    bool IsConfigured { get; }

    /// <summary>Posts to the Conora Slack channel. Returns false when the webhook URL is empty or Slack rejects the post.</summary>
    Task<bool> NotifyNewFeedbackAsync(SlackFeedbackNotice notice, CancellationToken ct);
}
