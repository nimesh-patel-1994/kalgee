using System.Linq.Expressions;

using Kalgee.Domain.Common;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Infrastructure.Persistence;

/// <summary>
/// Registers <c>e =&gt; e.CompanyId == context.CurrentCompanyId</c> as the query filter of every <see cref="ITenantOwned"/>
/// type, so a new tenant table cannot forget it (TS-001 step 4).
/// </summary>
internal static class TenantQueryFilterConvention
{
    public static void Apply(ModelBuilder modelBuilder, AppDbContext context)
    {
        var currentCompanyId = Expression.Property(Expression.Constant(context), nameof(AppDbContext.CurrentCompanyId));

        foreach (var entityType in modelBuilder.Model.GetEntityTypes()
                     .Where(t => typeof(ITenantOwned).IsAssignableFrom(t.ClrType) && t.BaseType is null)
                     .ToList())
        {
            var e = Expression.Parameter(entityType.ClrType, "e");
            var filter = Expression.Lambda(
                Expression.Equal(Expression.Property(e, nameof(ITenantOwned.CompanyId)), currentCompanyId),
                e);
            modelBuilder.Entity(entityType.ClrType).HasQueryFilter(filter);
        }
    }
}
