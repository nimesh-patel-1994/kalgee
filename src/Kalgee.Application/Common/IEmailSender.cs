namespace Kalgee.Application.Common;

public enum EmailTemplate
{
    PasswordReset,
    Invite,
    Notification,
}

/// <summary>An email built from a fixed template; no caller-supplied HTML (TS-002 step 11).</summary>
public sealed record EmailMessage(string To, string RecipientName, EmailTemplate Template, Uri Link)
{
    /// <summary>Subject and plain text of a <see cref="EmailTemplate.Notification"/>, themselves built from templates.</summary>
    public string? Subject { get; init; }

    public string? Text { get; init; }
}

/// <summary>Sends transactional email. Development uses the Mailpit catcher; saved platform settings replace it (TS-011).</summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}
