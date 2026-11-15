using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Common;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Kalgee.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Cross-tenant write guard (TS-001 step 5): added tenant entities get <c>company_id</c> from the context (client value
/// ignored); modifying or deleting another company's row throws <see cref="CrossTenantWriteException"/>.
/// </summary>
public sealed class TenantGuardInterceptor : SaveChangesInterceptor
{
    private readonly ITenantContext _tenant;

    public TenantGuardInterceptor(ITenantContext tenant)
    {
        _tenant = tenant;
    }

    /// <summary>The guard rule, separate from EF's save pipeline so it can be unit tested.</summary>
    public static void Apply(ChangeTracker tracker, ITenantContext tenant)
    {
        ArgumentNullException.ThrowIfNull(tracker);
        ArgumentNullException.ThrowIfNull(tenant);

        foreach (var entry in tracker.Entries<ITenantOwned>())
        {
            if (entry.State is EntityState.Added)
            {
                entry.Entity.CompanyId = tenant.CompanyId ?? throw new TenantContextMissingException();
            }
            else if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                var companyId = tenant.CompanyId ?? throw new TenantContextMissingException();
                var original = entry.Property(nameof(ITenantOwned.CompanyId)).OriginalValue;
                if (original is not Guid originalId || originalId != companyId || entry.Entity.CompanyId != companyId)
                {
                    throw new CrossTenantWriteException();
                }
            }
        }
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        if (eventData.Context is not null)
        {
            Apply(eventData.Context.ChangeTracker, _tenant);
        }

        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        return ValueTask.FromResult(SavingChanges(eventData, result));
    }
}
