using System.Text.Json;
using System.Text.Json.Serialization;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Audit;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Audit;

public sealed record AuditChangeDto
{
    [JsonPropertyName("old")]
    public JsonElement? OldValue { get; init; }

    [JsonPropertyName("new")]
    public JsonElement? NewValue { get; init; }
}

/// <summary>Contract schema <c>AuditEntry</c>.</summary>
public sealed record AuditEntryDto(Guid Id, DateTimeOffset OccurredAt, AuditActorKind ActorRoleKind, string EntityType, string Action)
{
    public Guid? ActorUserId { get; init; }

    public string? ActorName { get; init; }

    public bool ViaImpersonation { get; init; }

    public Guid? CompanyId { get; init; }

    public Guid? EntityId { get; init; }

    public IReadOnlyDictionary<string, AuditChangeDto>? Changes { get; init; }
}

public sealed record AuditQuery(int? Page, int? PageSize, DateTimeOffset? From, DateTimeOffset? To, string? EntityType, Guid? EntityId, Guid? ActorUserId);

/// <summary>The company's audit trail, newest first, always bounded by a date range (TS-004 step 5).</summary>
[AllowCrossTenantQuery("Only the names of the actors of the company's own entries; a Super Admin actor has no company.")]
public sealed class AuditQueryService
{
    public const int DefaultRangeDays = 30;
    public const int MaxRangeDays = 366;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly IAppDbContext _db;
    private readonly IClock _clock;

    public AuditQueryService(IAppDbContext db, IClock clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<PageResult<AuditEntryDto>> ListAsync(AuditQuery query, CancellationToken cancellationToken)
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

        if (query.EntityType is { Length: > 64 })
        {
            throw new ValidationFailedException("entityType", "entityType must have at most 64 characters.");
        }

        var entries = _db.AuditLog.AsNoTracking().Where(a => a.OccurredAt >= from);
        if (to is { } end)
        {
            entries = entries.Where(a => a.OccurredAt < end);
        }

        if (!string.IsNullOrEmpty(query.EntityType))
        {
            entries = entries.Where(a => a.EntityType == query.EntityType);
        }

        if (query.EntityId is { } entityId)
        {
            entries = entries.Where(a => a.EntityId == entityId);
        }

        if (query.ActorUserId is { } actorId)
        {
            entries = entries.Where(a => a.ActorUserId == actorId);
        }

        var total = await entries.LongCountAsync(cancellationToken);
        var rows = await entries.OrderByDescending(a => a.OccurredAt).ThenByDescending(a => a.Id)
            .Skip(page.Skip).Take(page.PageSize).ToListAsync(cancellationToken);

        var actorIds = rows.Where(r => r.ActorUserId != null).Select(r => r.ActorUserId!.Value).Distinct().ToList();
        var names = await _db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => actorIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName, cancellationToken);

        var items = rows.Select(r => new AuditEntryDto(r.Id, r.OccurredAt, r.ActorRoleKind, r.EntityType, r.Action)
        {
            ActorUserId = r.ActorUserId,
            ActorName = r.ActorUserId is { } id ? names.GetValueOrDefault(id) : null,
            ViaImpersonation = r.ViaImpersonation,
            CompanyId = r.CompanyId,
            EntityId = r.EntityId,
            Changes = r.Changes is null ? null : JsonSerializer.Deserialize<Dictionary<string, AuditChangeDto>>(r.Changes, Json),
        }).ToList();
        return PageResult<AuditEntryDto>.From(items, page, total);
    }
}
