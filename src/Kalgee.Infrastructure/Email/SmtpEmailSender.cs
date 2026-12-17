using System.Net;
using System.Net.Mail;
using System.Threading.Channels;

using Kalgee.Application.Auth;
using Kalgee.Application.Common;
using Kalgee.Infrastructure.Email.Templates;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kalgee.Infrastructure.Email;

/// <summary>
/// Configuration section <c>Email</c>, used while no email settings are saved in the platform settings. Development points at the
/// Mailpit catcher.
/// </summary>
public sealed class EmailOptions
{
    public const string SectionName = "Email";

    /// <summary>SMTP host; empty means email is not configured and messages are dropped with a warning.</summary>
    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = 1025;

    public string From { get; set; } = "no-reply@kalgee.local";

    /// <summary>The longest one send may take (SEC-014).</summary>
    public TimeSpan SendTimeout { get; set; } = TimeSpan.FromSeconds(30);
}

/// <summary>
/// Sends template emails over SMTP (TS-002 step 11). <see cref="SendAsync"/> only queues the message and a background loop
/// delivers it (an invoice email is delivered at once instead), so the caller's response time does not depend on the mail server (forgot-password answers the same for known
/// and unknown accounts).
/// shortcut(BE-010): the queue lives in memory (a restart loses queued mail, a failed send is logged and not retried); upgrade
/// with an outbox when mail must survive a restart.
/// shortcut(BE-032): <c>System.Net.Mail</c> signs in over STARTTLS only (no implicit TLS on port 465); upgrade the mail library
/// when the chosen provider needs it.
/// </summary>
public sealed partial class SmtpEmailSender : BackgroundService, IEmailSender
{
    private const int QueueCapacity = 500;

    private readonly Channel<EmailMessage> _queue = Channel.CreateBounded<EmailMessage>(new BoundedChannelOptions(QueueCapacity) { FullMode = BoundedChannelFullMode.DropWrite });
    private readonly EmailOptions _options;
    private readonly ILogger<SmtpEmailSender> _logger;
    private readonly ISavedSmtpSettings _saved;

    public SmtpEmailSender(IOptions<EmailOptions> options, ISavedSmtpSettings saved, ILogger<SmtpEmailSender> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value;
        _saved = saved;
        _logger = logger;
    }

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        // The user waits to hear whether the invoice email left, so it is delivered now and a failure reaches the caller.
        if (message.Template == EmailTemplate.InvoiceShare)
        {
            return DeliverAsync(message, cancellationToken);
        }

        if (!_queue.Writer.TryWrite(message))
        {
            LogDropped(message.Template, IdentifierMasker.Mask(message.To));
        }

        return Task.CompletedTask;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var message in _queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await DeliverAsync(message, stoppingToken);
            }
            // Reading the saved settings can fail too (database, secret store), and nothing may stop the loop.
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(ex.GetType().Name, message.Template, IdentifierMasker.Mask(message.To));
            }
        }
    }

    private async Task DeliverAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var server = await _saved.FindAsync(cancellationToken) ?? new SmtpSettings(_options.Host, _options.Port, _options.From);
        if (string.IsNullOrWhiteSpace(server.Host))
        {
            LogNotConfigured(message.Template);
            if (message.Template == EmailTemplate.InvoiceShare)
            {
                throw new InvalidOperationException("Email is not configured.");
            }

            return;
        }

        var content = EmailTemplates.Render(message);
        using var mail = new MailMessage(server.From, message.To) { Subject = content.Subject, Body = content.Text };
        if (message.SenderName is { } senderName)
        {
            mail.From = new MailAddress(server.From, senderName);
        }

        if (message.ReplyTo is { } replyTo)
        {
            mail.ReplyToList.Add(replyTo);
        }

        using var html = content.Html.Length == 0 ? null : AlternateView.CreateAlternateViewFromString(content.Html, null, "text/html");
        if (html is not null)
        {
            mail.AlternateViews.Add(html);
        }

        using var client = new SmtpClient(server.Host, server.Port);
        if (server.User is { } user && server.Password is { } password)
        {
            // A password never travels without TLS.
            client.EnableSsl = true;
            client.Credentials = new NetworkCredential(user, password);
        }

        // SmtpClient.Timeout applies to the synchronous Send only.
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.SendTimeout);
        try
        {
            await client.SendMailAsync(mail, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // As a cancellation it would end the delivery loop.
            throw new TimeoutException();
        }

        var recipient = IdentifierMasker.Mask(message.To);
        LogSent(message.Template, recipient);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Email {Template} sent to {Recipient}")]
    private partial void LogSent(EmailTemplate template, string recipient);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Email is not configured (Email:Host is empty); {Template} email dropped")]
    private partial void LogNotConfigured(EmailTemplate template);

    [LoggerMessage(Level = LogLevel.Error, Message = "Email queue is full; {Template} email to {Recipient} dropped")]
    private partial void LogDropped(EmailTemplate template, string recipient);

    [LoggerMessage(Level = LogLevel.Error, Message = "Email delivery failed with {ExceptionType}; {Template} email to {Recipient} not sent")]
    private partial void LogFailed(string exceptionType, EmailTemplate template, string recipient);
}
