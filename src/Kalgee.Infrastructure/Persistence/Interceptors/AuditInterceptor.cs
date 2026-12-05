using System.Reflection;
using System.Text.Json;

using Kalgee.Application.Common;
using Kalgee.Application.Secrets;
using Kalgee.Domain.Audit;
using Kalgee.Domain.Billing;
using Kalgee.Domain.Common;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Files;
using Kalgee.Domain.Secrets;
using Kalgee.Domain.Subscriptions;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Kalgee.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Adds one audit entry per changed <see cref="IAudited"/> record to the same save, so a change is never stored without its
/// audit row (TS-004). Runs after the audit-column and tenant-guard interceptors. Bulk updates (<c>ExecuteUpdate</c>) bypass it:
/// they are used only for session, token and counter columns, whose actions are recorded as security events.
/// </summary>
public sealed class AuditInterceptor : SaveChangesInterceptor
{
    /// <summary>Above this size the long values of an entry are cut.</summary>
    public const int MaxChangesBytes = 32 * 1024;

    public const string Mask = "***";
    public const string TruncatedMarker = "…[truncated]";

    private const int TruncatedValueLength = 512;

    private readonly RequestContext _request;
    private readonly IClock _clock;
    private readonly List<AuditLogEntry> _pending = [];

    public AuditInterceptor(RequestContext request, IClock clock)
    {
        _request = request;
        _clock = clock;
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Capture(eventData?.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Capture(eventData?.Context);
        return ValueTask.FromResult(result);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        _pending.Clear();
        return result;
    }

    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        _pending.Clear();
        return ValueTask.FromResult(result);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => Discard(eventData?.Context);

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Discard(eventData?.Context);
        return Task.CompletedTask;
    }

    public override void SaveChangesCanceled(DbContextEventData eventData) => Discard(eventData?.Context);

    public override Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default)
    {
        Discard(eventData?.Context);
        return Task.CompletedTask;
    }

    /// <summary>The entries of a save that did not happen must not be written by a retry.</summary>
    private void Discard(DbContext? context)
    {
        if (context is not null)
        {
            foreach (var entry in _pending)
            {
                context.Entry(entry).State = EntityState.Detached;
            }
        }

        _pending.Clear();
    }

    private void Capture(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        // Left over when a save failed without a notification: written again from the current state below.
        Discard(context);

        var tracked = context.ChangeTracker.Entries().ToList();
        var records = new Dictionary<(string Type, Guid Id), Record>();

        foreach (var entry in tracked.Where(e => e.Entity is IAudited and not AuditedLink
            && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
            && !e.Metadata.ClrType.IsDefined(typeof(NotAuditedAttribute), inherit: false)))
        {
            var type = TypeName(entry.Metadata.ClrType);
            var id = ((Entity)entry.Entity).Id;
            records[(type, id)] = new Record(CompanyOf(entry.Entity), ActionOf(entry), Changes(entry));
        }

        foreach (var group in tracked.Where(e => e.Entity is AuditedLink)
            .GroupBy(e => (((AuditedLink)e.Entity).AuditParentType, ((AuditedLink)e.Entity).AuditParentId, ((AuditedLink)e.Entity).AuditField)))
        {
            if (!group.Any(e => e.State is EntityState.Added or EntityState.Deleted))
            {
                continue;
            }

            // All links of the parent are loaded by the services, so the unchanged ones are part of both lists.
            var oldValues = Values(group, e => e.State != EntityState.Added);
            var newValues = Values(group, e => e.State != EntityState.Deleted);
            var key = (group.Key.AuditParentType, group.Key.AuditParentId);
            if (!records.TryGetValue(key, out var record))
            {
                var companyId = (group.First().Entity as ITenantOwned)?.CompanyId;
                record = new Record(companyId, "update", []);
                records[key] = record;
            }

            record.Changes[group.Key.AuditField] = (oldValues, newValues);
        }

        foreach (var (key, record) in records)
        {
            // A save that touched only skipped columns (failed sign-in counter, row version) leaves no entry.
            if (record.Changes.Count == 0 && record.Action == "update")
            {
                continue;
            }

            var audit = AuditEntries.Create(_request, _clock.UtcNow, record.CompanyId, key.Type, key.Id, record.Action, Serialize(record.Changes));
            _pending.Add(audit);
        }

        context.Set<AuditLogEntry>().AddRange(_pending);
    }

    private static string[]? Values(IEnumerable<EntityEntry> links, Func<EntityEntry, bool> which)
    {
        var values = links.Where(which).Select(e => ((AuditedLink)e.Entity).AuditValue).Order(StringComparer.Ordinal).ToArray();
        return values.Length == 0 ? null : values;
    }

    private static Dictionary<string, (object? Old, object? New)> Changes(EntityEntry entry)
    {
        var changes = new Dictionary<string, (object?, object?)>();
        foreach (var property in entry.Properties)
        {
            var info = property.Metadata.PropertyInfo;
            if (info is null || property.Metadata.IsPrimaryKey() || info.IsDefined(typeof(NotAuditedAttribute), inherit: true))
            {
                continue;
            }

            var before = entry.State == EntityState.Added ? null : property.OriginalValue;
            var after = entry.State == EntityState.Deleted ? null : property.CurrentValue;
            var unchanged = entry.State == EntityState.Modified
                ? property.Metadata.GetValueComparer().Equals(before, after)
                : before is null && after is null;
            if (unchanged)
            {
                continue;
            }

            var masked = info.IsDefined(typeof(AuditMaskedAttribute), inherit: true);
            changes[JsonNamingPolicy.CamelCase.ConvertName(info.Name)] = (Value(before, masked), Value(after, masked));
        }

        return changes;
    }

    private static object? Value(object? value, bool masked) => value switch
    {
        null => null,
        _ when masked => Mask,
        // Binary values are hashes or secrets.
        byte[] => Mask,
        Enum e => JsonNamingPolicy.SnakeCaseLower.ConvertName(e.ToString()),
        System.Net.IPAddress ip => ip.ToString(),
        _ => value,
    };

    /// <summary>The <c>changes</c> JSON; above <see cref="MaxChangesBytes"/> every long value is cut and marked.</summary>
    public static string? Serialize(IReadOnlyDictionary<string, (object? Old, object? New)> changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        if (changes.Count == 0)
        {
            return null;
        }

        var json = ToJson(changes, v => v);
        return System.Text.Encoding.UTF8.GetByteCount(json) <= MaxChangesBytes ? json : ToJson(changes, Truncate);
    }

    private static string ToJson(IReadOnlyDictionary<string, (object? Old, object? New)> changes, Func<object?, object?> map) =>
        JsonSerializer.Serialize(changes.ToDictionary(c => c.Key, c => new Dictionary<string, object?> { ["old"] = map(c.Value.Old), ["new"] = map(c.Value.New) }));

    private static object? Truncate(object? value)
    {
        if (value is null)
        {
            return null;
        }

        var text = value as string ?? JsonSerializer.Serialize(value);
        return text.Length <= TruncatedValueLength ? value : text[..TruncatedValueLength] + TruncatedMarker;
    }

    private static string TypeName(Type type) =>
        type.GetCustomAttribute<AuditNameAttribute>()?.Name ?? JsonNamingPolicy.CamelCase.ConvertName(type.Name);

    private static Guid? CompanyOf(object entity) => entity switch
    {
        ITenantOwned tenant => tenant.CompanyId,
        User user => user.CompanyId,
        Company company => company.Id,
        StoredFile file => file.CompanyId,
        Subscription subscription => subscription.CompanyId,
        SubscriptionInvoice invoice => invoice.CompanyId,
        SubscriptionPayment payment => payment.CompanyId,
        SecretValue secret => SecretScopes.CompanyOf(secret.Scope),
        _ => null,
    };

    private static string ActionOf(EntityEntry entry)
    {
        if (entry.State == EntityState.Added)
        {
            return "create";
        }

        if (entry.State == EntityState.Deleted)
        {
            return "delete";
        }

        if (entry.Entity is User user)
        {
            var status = entry.Property(nameof(User.Status));
            if (!Equals(status.OriginalValue, user.Status))
            {
                if (user.Status == UserStatus.Inactive)
                {
                    return "deactivate";
                }

                if (Equals(status.OriginalValue, UserStatus.Inactive))
                {
                    return "activate";
                }
            }
        }

        if (entry.Entity is Company company)
        {
            if (company.DeletedAt is not null && entry.Property(nameof(Company.DeletedAt)).OriginalValue is null)
            {
                return "delete";
            }

            if (!Equals(entry.Property(nameof(Company.Status)).OriginalValue, company.Status))
            {
                return "status-change";
            }
        }

        return "update";
    }

    private sealed record Record(Guid? CompanyId, string Action, Dictionary<string, (object? Old, object? New)> Changes);
}

/// <summary>Builds an audit entry with the actor, address and trace id of the current request (TS-004 step 3).</summary>
internal static class AuditEntries
{
    public static AuditLogEntry Create(RequestContext request, DateTimeOffset now, Guid? companyId, string entityType, Guid? entityId, string action, string? changes, (Guid? UserId, RoleKind RoleKind)? actor = null)
    {
        var userId = actor is { } given ? given.UserId : request.UserId;
        var roleKind = actor?.RoleKind ?? request.RoleKind;
        return new AuditLogEntry
        {
            // While acting as a company, a row without a company of its own belongs to that company's trail (TS-006 step 2).
            CompanyId = companyId ?? (request.ViaImpersonation ? request.CompanyId : null),
            OccurredAt = now,
            ActorUserId = userId,
            ActorRoleKind = roleKind switch
            {
                RoleKind.SuperAdmin => AuditActorKind.SuperAdmin,
                RoleKind.CompanyAdmin => AuditActorKind.CompanyAdmin,
                RoleKind.Staff => AuditActorKind.Staff,
                _ => request.TraceId is null ? AuditActorKind.System : AuditActorKind.Anonymous,
            },
            ViaImpersonation = request.ViaImpersonation,
            EntityType = entityType,
            EntityId = entityId,
            Action = action,
            Changes = changes,
            Ip = request.IpAddress,
            TraceId = request.TraceId is { Length: > 64 } trace ? trace[..64] : request.TraceId,
        };
    }
}
