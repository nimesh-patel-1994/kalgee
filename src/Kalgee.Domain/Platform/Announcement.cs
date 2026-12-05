using Kalgee.Domain.Common;

namespace Kalgee.Domain.Platform;

public enum AnnouncementKind
{
    Announcement,
    Maintenance,
}

/// <summary>A notice of the Super Admin to every company (TS-011 step 5). The body is plain text.</summary>
public sealed class Announcement : AuditedEntity
{
    public const int MaxTitleLength = 120;
    public const int MaxBodyLength = 2000;

    public required AnnouncementKind Kind { get; set; }

    public required string Title { get; set; }

    public required string Body { get; set; }

    public required DateTimeOffset StartsAt { get; set; }

    /// <summary>The first moment it is no longer shown; null for no end.</summary>
    public DateTimeOffset? EndsAt { get; set; }
}

/// <summary>One user has closed one announcement. Only ever added to; not audited, it is the user's own view.</summary>
public sealed class AnnouncementDismissal : Entity
{
    public required Guid UserId { get; init; }

    public required Guid AnnouncementId { get; init; }

    public required DateTimeOffset DismissedAt { get; init; }
}
