using Kalgee.Domain.Companies;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Kalgee.Application.Common;

/// <summary>The data access seen by application services: EF Core sets are the repositories (SD-101, SD-103).</summary>
public interface IAppDbContext
{
    DbSet<Company> Companies { get; }

    DbSet<User> Users { get; }

    DbSet<UserSession> UserSessions { get; }

    DbSet<PasswordResetToken> PasswordResetTokens { get; }

    /// <summary>For the few writes that need an explicit transaction.</summary>
    DatabaseFacade Database { get; }

    EntityEntry<TEntity> Entry<TEntity>(TEntity entity)
        where TEntity : class;

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
