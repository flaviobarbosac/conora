using Conora.Infrastructure.Email;
using Microsoft.Extensions.Configuration;

namespace Conora.Services;

public sealed record EmailPreviewItem(string Key, string Label, string Subject);

public sealed record EmailPreview(string Subject, string Html);

public sealed class EmailPreviewService
{
    private readonly IConfiguration _config;

    public EmailPreviewService(IConfiguration config) => _config = config;

    public IReadOnlyList<EmailPreviewItem> List()
        => ConoraEmailCatalog.Previews(EmailLayoutFactory.PublicWebBase(_config))
            .Select(email => new EmailPreviewItem(email.Key, email.Label, email.Subject))
            .ToList();

    public EmailPreview? Render(string key)
    {
        var email = ConoraEmailCatalog.Find(key, EmailLayoutFactory.PublicWebBase(_config));
        if (email is null)
            return null;

        var html = EmailLayoutFactory.Create(_config).RenderHtml(email.Content);
        return new EmailPreview(email.Subject, html);
    }
}
