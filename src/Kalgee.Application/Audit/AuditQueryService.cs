using System.Text.Json;
using System.Text.Json.Serialization;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Audit;
using Kalgee.Domain.Files;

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

    /// <summary>Id → name of the records this entry refers to. An id the caller may not see, or that is gone, is left out.</summary>
    public IReadOnlyDictionary<string, string> Labels { get; init; } = new Dictionary<string, string>();
}

public sealed record AuditQuery(int? Page, int? PageSize, DateTimeOffset? From, DateTimeOffset? To, string? EntityType, Guid? EntityId, Guid? ActorUserId);

public sealed record PlatformAuditQuery(int? Page, int? PageSize, DateTimeOffset? From, DateTimeOffset? To, Guid? CompanyId, Guid? ActorUserId);

/// <summary>
/// The company's audit trail (TS-004 step 5) and the Super Admin's activity log (TS-011 step 7), newest first, always bounded by a
/// date range.
/// </summary>
[AllowCrossTenantQuery("The names of actors, who may have no company; the names behind referenced ids, narrowed to the caller's company; and the platform's log of Super Admin actions across companies.")]
public sealed class AuditQueryService
{
    public const int DefaultRangeDays = 30;
    public const int MaxRangeDays = 366;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>The changed fields that hold the id of a record with a name (TS-023).</summary>
    private static readonly Dictionary<string, Referenced> ReferenceFields = new(StringComparer.Ordinal)
    {
        ["companyId"] = Referenced.Company,
        ["adminRoleId"] = Referenced.AdminRole,
        ["roleId"] = Referenced.Role,
        ["roleIds"] = Referenced.Role,
        ["userId"] = Referenced.User,
        ["requestedBy"] = Referenced.User,
        ["photoFileId"] = Referenced.File,
        ["logoFileId"] = Referenced.Logo,
    };

    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ITenantContext _tenant;

    public AuditQueryService(IAppDbContext db, IClock clock, ITenantContext tenant)
    {
        _db = db;
        _clock = clock;
        _tenant = tenant;
    }

    private enum Referenced
    {
        Company,
        AdminRole,
        Role,
        User,
        File,
        Logo,
    }

    public async Task<PageResult<AuditEntryDto>> ListAsync(AuditQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var entries = InRange(_db.AuditLog, query.From, query.To);
        if (query.EntityType is { Length: > 64 })
        {
            throw new ValidationFailedException("entityType", "entityType must have at most 64 characters.");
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

        var companyOfCaller = _tenant.CompanyId ?? throw new ForbiddenException();
        return await PageAsync(entries, page, companyOfCaller, cancellationToken);
    }

    /// <summary>
    /// What Super Admins did, 'login as' included, across all companies or in one (index <c>ix_audit_log_actor_kind_occurred</c>).
    /// </summary>
    public async Task<PageResult<AuditEntryDto>> ListPlatformAsync(PlatformAuditQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var entries = InRange(_db.AuditLog.IgnoreQueryFilters(), query.From, query.To)
            .Where(a => a.ActorRoleKind == AuditActorKind.SuperAdmin);
        if (query.CompanyId is { } companyId)
        {
            entries = entries.Where(a => a.CompanyId == companyId);
        }

        if (query.ActorUserId is { } actorId)
        {
            entries = entries.Where(a => a.ActorUserId == actorId);
        }

        return await PageAsync(entries, page, labelScope: null, cancellationToken);
    }

    private IQueryable<AuditLogEntry> InRange(IQueryable<AuditLogEntry> log, DateTimeOffset? requestedFrom, DateTimeOffset? requestedTo)
    {
        var (from, to) = Range(_clock.UtcNow, requestedFrom, requestedTo);
        var entries = log.AsNoTracking().Where(a => a.OccurredAt >= from);
        return to is { } end ? entries.Where(a => a.OccurredAt < end) : entries;
    }

    /// <summary>The date range of a log: from inclusive (default 30 days ago), to exclusive (open when not sent), at most 366 days.</summary>
    internal static (DateTimeOffset From, DateTimeOffset? To) Range(DateTimeOffset now, DateTimeOffset? requestedFrom, DateTimeOffset? requestedTo)
    {
        var from = (requestedFrom ?? now.AddDays(-DefaultRangeDays)).ToUniversalTime();
        var to = requestedTo?.ToUniversalTime();
        if (from >= (to ?? now))
        {
            throw new ValidationFailedException("from", "from must be before to.");
        }

        if ((to ?? now) - from > TimeSpan.FromDays(MaxRangeDays))
        {
            throw new ValidationFailedException("from", $"The date range must not be longer than {MaxRangeDays} days.");
        }

        return (from, to);
    }

    /// <param name="labelScope">The company whose records may be named; null for the platform log, which may name any.</param>
    private async Task<PageResult<AuditEntryDto>> PageAsync(
        IQueryable<AuditLogEntry> entries, PageRequest page, Guid? labelScope, CancellationToken cancellationToken)
    {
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

        var references = items.Select(References).ToList();
        var labels = await NamesAsync([.. references.SelectMany(r => r)], labelScope, cancellationToken);
        var labelled = items.Select((item, i) => item with
        {
            Labels = references[i].Select(r => r.Id).Distinct().Where(labels.ContainsKey).ToDictionary(id => id.ToString(), id => labels[id]),
        }).ToList();
        return PageResult<AuditEntryDto>.From(labelled, page, total);
    }

    /// <summary>The ids an entry refers to: its company and the id fields among its changes.</summary>
    private static List<(Referenced Kind, Guid Id)> References(AuditEntryDto entry)
    {
        var references = new List<(Referenced, Guid)>();
        if (entry.CompanyId is { } companyId)
        {
            references.Add((Referenced.Company, companyId));
        }

        foreach (var (field, change) in entry.Changes ?? new Dictionary<string, AuditChangeDto>())
        {
            if (!ReferenceFields.TryGetValue(field, out var kind))
            {
                continue;
            }

            foreach (var value in new[] { change.OldValue, change.NewValue })
            {
                if (value is not { } element)
                {
                    continue;
                }

                // A single id, or the list of ids of a link such as a user's roles.
                JsonElement[] values = element.ValueKind == JsonValueKind.Array ? [.. element.EnumerateArray()] : [element];
                foreach (var one in values)
                {
                    if (one.ValueKind == JsonValueKind.String && one.TryGetGuid(out var id))
                    {
                        references.Add((kind, id));
                    }
                }
            }
        }

        return references;
    }

    /// <summary>At most one query per kind of record for the whole page.</summary>
    private async Task<Dictionary<Guid, string>> NamesAsync(
        List<(Referenced Kind, Guid Id)> references, Guid? scope, CancellationToken cancellationToken)
    {
        var names = new Dictionary<Guid, string>();
        List<Guid> Of(params Referenced[] kinds) => [.. references.Where(r => kinds.Contains(r.Kind)).Select(r => r.Id).Distinct()];
        async Task AddAsync(List<Guid> ids, IQueryable<KeyValuePair<Guid, string>> query)
        {
            if (ids.Count == 0)
            {
                return;
            }

            foreach (var (id, name) in await query.ToListAsync(cancellationToken))
            {
                names[id] = name;
            }
        }

        var companies = Of(Referenced.Company);
        await AddAsync(companies, _db.Companies.AsNoTracking()
            .Where(c => companies.Contains(c.Id) && (scope == null || c.Id == scope))
            .Select(c => new KeyValuePair<Guid, string>(c.Id, c.Name)));
        // Admin roles are platform records; a company's trail refers only to those given to its own Admin.
        var adminRoles = Of(Referenced.AdminRole);
        await AddAsync(adminRoles, _db.AdminRoles.AsNoTracking()
            .Where(r => adminRoles.Contains(r.Id))
            .Select(r => new KeyValuePair<Guid, string>(r.Id, r.Name)));
        var roles = Of(Referenced.Role);
        await AddAsync(roles, _db.Roles.IgnoreQueryFilters().AsNoTracking()
            .Where(r => roles.Contains(r.Id) && (scope == null || r.CompanyId == scope))
            .Select(r => new KeyValuePair<Guid, string>(r.Id, r.Name)));
        var users = Of(Referenced.User);
        await AddAsync(users, _db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => users.Contains(u.Id) && (scope == null || u.CompanyId == scope))
            .Select(u => new KeyValuePair<Guid, string>(u.Id, u.FullName)));
        // A company's logo is a platform file (no company); every other file must be the caller's own.
        var files = Of(Referenced.File, Referenced.Logo);
        var logos = Of(Referenced.Logo);
        await AddAsync(files, _db.Files.IgnoreQueryFilters().AsNoTracking()
            .Where(f => files.Contains(f.Id)
                && (scope == null || f.CompanyId == scope
                    || (f.CompanyId == null && f.Purpose == StoredFile.PurposeCompanyLogo && logos.Contains(f.Id))))
            .Select(f => new KeyValuePair<Guid, string>(f.Id, f.OriginalName)));
        return names;
    }
}
