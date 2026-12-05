using FluentValidation;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Platform;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Platform;

public record AnnouncementWriteRequest
{
    public required AnnouncementKind Kind { get; init; }

    public required string Title { get; init; }

    public required string Body { get; init; }

    public required DateTimeOffset StartsAt { get; init; }

    public DateTimeOffset? EndsAt { get; init; }
}

public sealed record AnnouncementUpdateRequest : AnnouncementWriteRequest
{
    public required long Version { get; init; }
}

/// <summary>Contract schema <c>Announcement</c>.</summary>
public sealed record AnnouncementDto(Guid Id, AnnouncementKind Kind, string Title, string Body, DateTimeOffset StartsAt, long Version)
{
    public DateTimeOffset? EndsAt { get; init; }
}

public sealed class AnnouncementWriteRequestValidator : AbstractValidator<AnnouncementWriteRequest>
{
    public AnnouncementWriteRequestValidator()
    {
        RuleFor(r => r.Kind).IsInEnum();
        RuleFor(r => r.Title).NotEmpty().MaximumLength(Announcement.MaxTitleLength);
        RuleFor(r => r.Body).NotEmpty().MaximumLength(Announcement.MaxBodyLength);
        RuleFor(r => r.StartsAt).NotEmpty();
        RuleFor(r => r.EndsAt).Must((r, endsAt) => endsAt is null || endsAt > r.StartsAt).WithMessage("The end must be after the start.");
    }
}

public sealed class AnnouncementUpdateRequestValidator : AbstractValidator<AnnouncementUpdateRequest>
{
    public AnnouncementUpdateRequestValidator()
    {
        Include(new AnnouncementWriteRequestValidator());
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
    }
}

/// <summary>
/// Announcements of the Super Admin and what each company user still has to see (TS-011 step 5). An announcement is the same for
/// every company; a dismissal belongs to the caller alone.
/// </summary>
public sealed class AnnouncementService
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ITenantContext _tenant;
    private readonly ICurrentUser _user;

    public AnnouncementService(IAppDbContext db, IClock clock, ITenantContext tenant, ICurrentUser user)
    {
        _db = db;
        _clock = clock;
        _tenant = tenant;
        _user = user;
    }

    /// <summary>All of them, the latest start first.</summary>
    public async Task<PageResult<AnnouncementDto>> ListAsync(int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        var total = await _db.Announcements.LongCountAsync(cancellationToken);
        var rows = await _db.Announcements.AsNoTracking()
            .OrderByDescending(a => a.StartsAt).ThenByDescending(a => a.Id)
            .Skip(request.Skip).Take(request.PageSize)
            .ToListAsync(cancellationToken);
        return PageResult<AnnouncementDto>.From([.. rows.Select(ToDto)], request, total);
    }

    public async Task<AnnouncementDto> CreateAsync(AnnouncementWriteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var announcement = new Announcement
        {
            Kind = request.Kind,
            Title = request.Title.Trim(),
            Body = request.Body.Trim(),
            StartsAt = request.StartsAt.ToUniversalTime(),
            EndsAt = request.EndsAt?.ToUniversalTime(),
        };
        _db.Announcements.Add(announcement);
        await _db.SaveChangesAsync(cancellationToken);
        return ToDto(announcement);
    }

    public async Task<AnnouncementDto> UpdateAsync(Guid announcementId, AnnouncementUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var announcement = await _db.Announcements.FirstOrDefaultAsync(a => a.Id == announcementId, cancellationToken)
            ?? throw new NotFoundException();
        RowVersion.Ensure(announcement, request.Version);
        announcement.Kind = request.Kind;
        announcement.Title = request.Title.Trim();
        announcement.Body = request.Body.Trim();
        announcement.StartsAt = request.StartsAt.ToUniversalTime();
        announcement.EndsAt = request.EndsAt?.ToUniversalTime();
        await _db.SaveChangesAsync(cancellationToken);
        return ToDto(announcement);
    }

    /// <summary>
    /// Running ones the caller has not dismissed, maintenance first. A caller without a company (the Super Admin) is shown none.
    /// </summary>
    public async Task<PageResult<AnnouncementDto>> ListActiveAsync(int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        if (_tenant.CompanyId is null)
        {
            return PageResult<AnnouncementDto>.From([], request, 0);
        }

        var now = _clock.UtcNow;
        var userId = _user.UserId ?? throw new ForbiddenException();
        var active = _db.Announcements.AsNoTracking().Where(a => a.StartsAt <= now && (a.EndsAt == null || a.EndsAt > now)
            && !_db.AnnouncementDismissals.Any(d => d.AnnouncementId == a.Id && d.UserId == userId));
        var total = await active.LongCountAsync(cancellationToken);
        var rows = await active
            .OrderByDescending(a => a.Kind == AnnouncementKind.Maintenance).ThenByDescending(a => a.StartsAt).ThenByDescending(a => a.Id)
            .Skip(request.Skip).Take(request.PageSize)
            .ToListAsync(cancellationToken);
        return PageResult<AnnouncementDto>.From([.. rows.Select(ToDto)], request, total);
    }

    /// <summary>
    /// For the caller only; dismissing twice changes nothing. One that has not started is a 404; one that ended meanwhile is
    /// accepted.
    /// </summary>
    public async Task DismissAsync(Guid announcementId, CancellationToken cancellationToken)
    {
        if (_tenant.CompanyId is null || _user.UserId is not { } userId)
        {
            throw new ForbiddenException();
        }

        var now = _clock.UtcNow;
        if (!await _db.Announcements.AnyAsync(a => a.Id == announcementId && a.StartsAt <= now, cancellationToken))
        {
            throw new NotFoundException();
        }

        if (await _db.AnnouncementDismissals.AnyAsync(d => d.AnnouncementId == announcementId && d.UserId == userId, cancellationToken))
        {
            return;
        }

        _db.AnnouncementDismissals.Add(new AnnouncementDismissal { UserId = userId, AnnouncementId = announcementId, DismissedAt = now });
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (UniqueViolationRetry.IsUniqueViolation(ex))
        {
            // A parallel request of the same user dismissed it first.
        }
    }

    private static AnnouncementDto ToDto(Announcement a) => new(a.Id, a.Kind, a.Title, a.Body, a.StartsAt, a.Version) { EndsAt = a.EndsAt };
}
