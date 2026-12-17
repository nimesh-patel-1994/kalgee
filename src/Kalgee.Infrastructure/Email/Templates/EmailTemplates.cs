using System.Net;

using Kalgee.Application.Common;

namespace Kalgee.Infrastructure.Email.Templates;

public sealed record EmailContent(string Subject, string Text, string Html);

/// <summary>
/// The reset, invite and notification emails (plain text plus simple HTML) and the invoice link (plain text only). Every variable part is HTML-encoded; there is no
/// user-controlled HTML (TS-002 step 11).
/// </summary>
public static class EmailTemplates
{
    public static EmailContent Render(EmailMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return message.Template switch
        {
            EmailTemplate.PasswordReset => Build(
                message,
                "Reset your Kalagee password",
                "We received a request to reset your Kalagee password. Open this link within 30 minutes to choose a new one:",
                "If you did not ask for this, you can ignore this email; your password stays the same."),
            EmailTemplate.Invite => Build(
                message,
                "Set your Kalagee password",
                "An account was created for you on Kalagee. Open this link within 72 hours to set your password:",
                "If you did not expect this, you can ignore this email."),
            EmailTemplate.Notification => Build(
                message,
                message.Subject ?? throw new ArgumentException("A notification email needs a subject.", nameof(message)),
                message.Text ?? throw new ArgumentException("A notification email needs a text.", nameof(message)),
                "You can switch these emails off in your notification preferences."),
            // Plain text only: the company, buyer and item words in it never become HTML (TS-031 step 7).
            EmailTemplate.InvoiceShare => new EmailContent(
                message.Subject ?? throw new ArgumentException("An invoice email needs a subject.", nameof(message)),
                $"Hello{(message.RecipientName.Length == 0 ? string.Empty : " " + message.RecipientName)},\n\n{message.Text ?? throw new ArgumentException("An invoice email needs a text.", nameof(message))}\n",
                string.Empty),
            _ => throw new ArgumentOutOfRangeException(nameof(message)),
        };
    }

    private static EmailContent Build(EmailMessage message, string subject, string lead, string closing)
    {
        var link = message.Link.AbsoluteUri;
        var text = $"Hello {message.RecipientName},\n\n{lead}\n{link}\n\n{closing}\n";
        var html = $"<p>Hello {WebUtility.HtmlEncode(message.RecipientName)},</p><p>{WebUtility.HtmlEncode(lead)}</p>"
            + $"<p><a href=\"{WebUtility.HtmlEncode(link)}\">{WebUtility.HtmlEncode(link)}</a></p><p>{closing}</p>";
        return new EmailContent(subject, text, html);
    }
}
