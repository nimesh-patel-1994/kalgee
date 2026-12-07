using FluentValidation;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Notifications;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Notifications;

/// <summary>Contract schema <c>Notification</c>.</summary>
public sealed record NotificationDto(Guid Id, NotificationType Type, string Title, string Body, DateTimeOffset CreatedAt)
{
    public string? Link { get; init; }

    public DateTimeOffset? ReadAt { get; init; }
}

public sealed record UnreadCountDto(int Unread);

public sealed record NotificationPreferenceDto
{
    public required NotificationType Type { get; init; }

    public required bool Email { get; init; }
}

public sealed record NotificationPreferencesDto
{
    public required IReadOnlyList<NotificationPreferenceDto> Preferences { get; init; }
}

public sealed class NotificationPreferencesValidator : AbstractValidator<NotificationPreferencesDto>
{
    public NotificationPreferencesValidator()
    {
        RuleFor(r => r.Preferences).Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(p => p.Count <= 20).WithMessage("At most 20 preferences are allowed.")
            .Must(p => p.All(i => i is not null && Enum.IsDefined(i.Type))).WithMessage("Every preference needs a known type.")
            .Must(p => p.Select(i => i.Type).Distinct().Count() == p.Count).WithMessage("Each type may appear once.");
    }
}

public sealed record NotificationQuery(int? Page, int? PageSize, DateTimeOffset? From, DateTimeOffset? To, bool? UnreadOnly);

/// <summary>
/// The caller's own notifications and email preferences (SEC-BE-016). A caller without a company (the Super Admin) has none. The
/// tenant query filter keeps the rows to the company, and every query names the caller.
/// </summary>
public sealed class NotificationInboxService
{
    public const int DefaultRangeDays = 30;
    public const int MaxRangeDays = 366;

    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ITenantContext _tenant;
    private readonly ICurrentUser _user;

    public NotificationInboxService(IAppDbContext db, IClock clock, ITenantContext tenant, ICurrentUser user)
    {
        _db = db;
        _clock = clock;
        _tenant = tenant;
        _user = user;
    }

    private Guid UserId => _user.UserId ?? throw new ForbiddenException();

    /// <summary>Newest first, bounded by a date range (index <c>ix_notifications_user_created</c>).</summary>
    public async Task<PageResult<NotificationDto>> ListAsync(NotificationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var now = _clock.UtcNow;
        var from = (query.From ?? now.AddDays(-DefaultRangeDays)).ToUniversalTime();
        var to = query.To?.ToUniversalTime();
        if (from >= (to ?? now))
        {
            throw new ValidationFailedException("from", "from must be before to.");
        }

        if ((to ?? now) - from > TimeSpan.FromDays(MaxRangeDays))
        {
            throw new ValidationFailedException("from", $"The date range must not be longer than {MaxRangeDays} days.");
        }

        if (_tenant.CompanyId is null)
        {
            return PageResult<NotificationDto>.From([], page, 0);
        }

        var rows = Own().Where(n => n.CreatedAt >= from);
        if (to is { } end)
        {
            rows = rows.Where(n => n.CreatedAt < end);
        }

        if (query.UnreadOnly == true)
        {
            rows = rows.Where(n => n.ReadAt == null);
        }

        var total = await rows.LongCountAsync(cancellationToken);
        var items = await rows.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
            .Skip(page.Skip).Take(page.PageSize)
            .Select(n => new NotificationDto(n.Id, n.Type, n.Title, n.Body, n.CreatedAt) { Link = n.Link, ReadAt = n.ReadAt })
            .ToListAsync(cancellationToken);
        return PageResult<NotificationDto>.From(items, page, total);
    }

    public async Task<UnreadCountDto> UnreadCountAsync(CancellationToken cancellationToken) =>
        new(_tenant.CompanyId is null ? 0 : await Own().CountAsync(n => n.ReadAt == null, cancellationToken));

    /// <summary>Another user's id is a 404; reading twice keeps the first time.</summary>
    public async Task MarkReadAsync(Guid notificationId, CancellationToken cancellationToken)
    {
        if (_tenant.CompanyId is null || !await Own().AnyAsync(n => n.Id == notificationId, cancellationToken))
        {
            throw new NotFoundException();
        }

        await MarkAsync(Own().Where(n => n.Id == notificationId), cancellationToken);
    }

    public async Task MarkAllReadAsync(CancellationToken cancellationToken)
    {
        if (_tenant.CompanyId is not null)
        {
            await MarkAsync(Own(), cancellationToken);
        }
    }

    public async Task<NotificationPreferencesDto> GetPreferencesAsync(CancellationToken cancellationToken)
    {
        var userId = UserId;
        var saved = _tenant.CompanyId is null
            ? new Dictionary<NotificationType, bool>()
            : await _db.NotificationPreferences.Where(p => p.UserId == userId).ToDictionaryAsync(p => p.Type, p => p.EmailEnabled, cancellationToken);
        return new NotificationPreferencesDto
        {
            Preferences = [.. Enum.GetValues<NotificationType>().Select(t => new NotificationPreferenceDto
            {
                Type = t,
                Email = saved.GetValueOrDefault(t, NotificationTypes.EmailDefault(t)),
            })],
        };
    }

    /// <summary>Changes the types named; the others stay as they are.</summary>
    public async Task<NotificationPreferencesDto> UpdatePreferencesAsync(NotificationPreferencesDto request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var companyId = _tenant.CompanyId ?? throw new ForbiddenException();
        var userId = UserId;
        await UniqueViolationRetry.RunAsync(async () =>
        {
            var saved = await _db.NotificationPreferences.Where(p => p.UserId == userId).ToListAsync(cancellationToken);
            var added = new List<NotificationPreference>();
            foreach (var wanted in request.Preferences)
            {
                var row = saved.Find(p => p.Type == wanted.Type);
                if (row is null)
                {
                    row = new NotificationPreference { CompanyId = companyId, UserId = userId, Type = wanted.Type };
                    added.Add(row);
                    _db.NotificationPreferences.Add(row);
                }

                row.EmailEnabled = wanted.Email;
            }

            try
            {
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                // The retry reads the rows again, so the ones that failed must not be added twice.
                foreach (var row in added)
                {
                    _db.Entry(row).State = EntityState.Detached;
                }

                throw;
            }
        });
        return await GetPreferencesAsync(cancellationToken);
    }

    private IQueryable<Notification> Own()
    {
        var userId = UserId;
        return _db.Notifications.AsNoTracking().Where(n => n.UserId == userId);
    }

    private Task<int> MarkAsync(IQueryable<Notification> rows, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var userId = UserId;
        // A bulk update: no version conflict when the same notification is opened twice.
        return rows.Where(n => n.ReadAt == null).ExecuteUpdateAsync(
            set => set.SetProperty(n => n.ReadAt, now).SetProperty(n => n.UpdatedAt, now).SetProperty(n => n.UpdatedBy, userId),
            cancellationToken);
    }
}
