using Kalgee.Application.Common;
using Kalgee.Domain.Common;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Kalgee.Infrastructure.Persistence.Interceptors;

/// <summary>Stamps <c>created_*</c> and <c>updated_*</c> from the server clock and the signed-in user; client values are ignored (REQ-NFR-005).</summary>
public sealed class AuditColumnsInterceptor : SaveChangesInterceptor
{
    private readonly IClock _clock;
    private readonly ICurrentUser _user;

    public AuditColumnsInterceptor(IClock clock, ICurrentUser user)
    {
        _clock = clock;
        _user = user;
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Stamp(eventData.Context?.ChangeTracker);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Stamp(eventData.Context?.ChangeTracker);
        return ValueTask.FromResult(result);
    }

    private void Stamp(ChangeTracker? tracker)
    {
        if (tracker is null)
        {
            return;
        }

        var now = _clock.UtcNow;
        foreach (var entry in tracker.Entries<AuditedEntity>())
        {
            if (entry.State is EntityState.Added)
            {
                entry.Entity.Stamp(now, _user.UserId, isNew: true);
            }
            else if (entry.State is EntityState.Modified)
            {
                entry.Entity.Stamp(now, _user.UserId, isNew: false);
                entry.Property(nameof(AuditedEntity.CreatedAt)).IsModified = false;
                entry.Property(nameof(AuditedEntity.CreatedBy)).IsModified = false;
            }
        }
    }
}
