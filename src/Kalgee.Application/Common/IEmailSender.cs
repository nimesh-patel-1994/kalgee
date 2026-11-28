namespace Kalgee.Application.Common;

public enum EmailTemplate
{
    PasswordReset,
    Invite,
}

/// <summary>An email built from a fixed template; no caller-supplied HTML (TS-002 step 11).</summary>
public sealed record EmailMessage(string To, string RecipientName, EmailTemplate Template, Uri Link);

/// <summary>Sends transactional email. Development uses the Mailpit catcher; real provider settings arrive in WB-1.2.4.</summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken);
}
