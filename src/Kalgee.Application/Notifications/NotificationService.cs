using Kalgee.Application.Auth;
using Kalgee.Application.Common;
using Kalgee.Domain.Notifications;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kalgee.Application.Notifications;

/// <summary>Creates notifications for company users (TS-009 step 5).</summary>
public interface INotificationService
{
    /// <summary>The Company Admins who can be notified.</summary>
    Task<IReadOnlyList<User>> CompanyAdminsAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>
    /// Adds the in-app rows to the context, so the caller's save and transaction decide whether they exist; a user who already has
    /// one with this key gets nothing. Returns the emails of those whose preference allows them: pass them to
    /// <see cref="SendEmailsAsync"/> after the commit.
    /// </summary>
    Task<IReadOnlyList<EmailMessage>> NotifyAsync(IReadOnlyCollection<User> users, NotificationContent content, CancellationToken cancellationToken);

    /// <summary>Queues the emails. A failure is logged and undoes nothing.</summary>
    Task SendEmailsAsync(IReadOnlyList<EmailMessage> emails, CancellationToken cancellationToken);
}

[AllowCrossTenantQuery("Called by jobs and platform actions without a tenant: reads the admins of one named company and the keys and preferences of the users being notified.")]
public sealed partial class NotificationService : INotificationService
{
    private readonly IAppDbContext _db;
    private readonly IEmailSender _email;
    private readonly AuthOptions _options;
    private readonly ILogger<NotificationService> _logger;

    public NotificationService(IAppDbContext db, IEmailSender email, IOptions<AuthOptions> options, ILogger<NotificationService> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _db = db;
        _email = email;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<IReadOnlyList<User>> CompanyAdminsAsync(Guid companyId, CancellationToken cancellationToken) =>
        await _db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.CompanyId == companyId && u.RoleKind == RoleKind.CompanyAdmin
                && (u.Status == UserStatus.Active || u.Status == UserStatus.Invited))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<EmailMessage>> NotifyAsync(
        IReadOnlyCollection<User> users, NotificationContent content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(users);
        ArgumentNullException.ThrowIfNull(content);
        var ids = users.Select(u => u.Id).ToList();
        var notified = await _db.Notifications.IgnoreQueryFilters()
            .Where(n => ids.Contains(n.UserId) && n.DedupeKey == content.DedupeKey)
            .Select(n => n.UserId)
            .ToListAsync(cancellationToken);
        var preferences = await _db.NotificationPreferences.IgnoreQueryFilters()
            .Where(p => ids.Contains(p.UserId) && p.Type == content.Type)
            .ToDictionaryAsync(p => p.UserId, p => p.EmailEnabled, cancellationToken);
        var emailDefault = NotificationTypes.EmailDefault(content.Type);

        var emails = new List<EmailMessage>();
        foreach (var user in users.Where(u => !notified.Contains(u.Id)))
        {
            _db.Notifications.Add(new Notification
            {
                CompanyId = user.CompanyId ?? throw new InvalidOperationException("Only company users are notified."),
                UserId = user.Id,
                Type = content.Type,
                Title = content.Title,
                Body = content.Body,
                Link = content.Link,
                DedupeKey = content.DedupeKey,
            });
            if (preferences.GetValueOrDefault(user.Id, emailDefault) && !string.IsNullOrEmpty(user.Email))
            {
                var app = _options.AdminBaseUrl ?? throw new InvalidOperationException("Auth:AdminBaseUrl is not configured.");
                emails.Add(new EmailMessage(user.Email, user.FullName, EmailTemplate.Notification, app)
                {
                    Subject = content.Title,
                    Text = content.Body,
                });
            }
        }

        return emails;
    }

    public async Task SendEmailsAsync(IReadOnlyList<EmailMessage> emails, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(emails);
        foreach (var email in emails)
        {
            try
            {
                await _email.SendAsync(email, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogEmailFailed(ex.GetType().Name);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "A notification email was not queued: {ExceptionType}")]
    private partial void LogEmailFailed(string exceptionType);
}
