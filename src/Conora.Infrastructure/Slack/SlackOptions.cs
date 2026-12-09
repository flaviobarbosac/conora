namespace Conora.Infrastructure.Slack;

public sealed class SlackOptions
{
    public const string SectionName = "Slack";

    /// <summary>Incoming webhook of the Conora channel. Empty disables every post.</summary>
    public string WebhookUrl { get; set; } = "";

    /// <summary>Channel the webhook posts into. The URL itself chooses the channel in Slack.</summary>
    public string Channel { get; set; } = "#conora";

    /// <summary>
    /// People who must be members of that channel to see the posts.
    /// The webhook does not invite them; Slack does that in the channel settings.
    /// </summary>
    public string[] Members { get; set; } =
    [
        "flaviobarbosa.vix@gmail.com",
        "lelcampos2009@gmail.com",
        "lelcampos34@gmail.com"
    ];

    public bool IsReady => !string.IsNullOrWhiteSpace(WebhookUrl);
}
