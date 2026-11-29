using Kalgee.Domain.Access;
using Kalgee.Domain.Audit;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Files;
using Kalgee.Domain.Subscriptions;
using Kalgee.Domain.Tax;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Kalgee.Application.Common;

/// <summary>The data access seen by application services: EF Core sets are the repositories (SD-101, SD-103).</summary>
public interface IAppDbContext
{
    DbSet<Company> Companies { get; }

    DbSet<CompanyStatusChange> CompanyStatusHistory { get; }

    DbSet<GstState> GstStates { get; }

    DbSet<User> Users { get; }

    DbSet<UserSession> UserSessions { get; }

    DbSet<PasswordResetToken> PasswordResetTokens { get; }

    DbSet<AppModule> Modules { get; }

    DbSet<AdminRole> AdminRoles { get; }

    DbSet<AdminRolePermission> AdminRolePermissions { get; }

    DbSet<Role> Roles { get; }

    DbSet<RolePermission> RolePermissions { get; }

    DbSet<UserRole> UserRoles { get; }

    /// <summary>Append-only; written by the audit interceptor and the audit writer only.</summary>
    DbSet<AuditLogEntry> AuditLog { get; }

    DbSet<StoredFile> Files { get; }

    DbSet<Plan> Plans { get; }

    DbSet<Subscription> Subscriptions { get; }

    /// <summary>Only ever added to.</summary>
    DbSet<SubscriptionEvent> SubscriptionEvents { get; }

    /// <summary>For the few writes that need an explicit transaction.</summary>
    DatabaseFacade Database { get; }

    EntityEntry<TEntity> Entry<TEntity>(TEntity entity)
        where TEntity : class;

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
