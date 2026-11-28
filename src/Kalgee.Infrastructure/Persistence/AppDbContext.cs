using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Infrastructure.Persistence;

/// <summary>
/// The one EF Core context (SD-103). Tables use snake_case names (set in the options), tenant tables get the global
/// query filter by convention (SD-105), concurrency uses PostgreSQL <c>xmin</c>.
/// </summary>
public class AppDbContext : DbContext, IAppDbContext
{
    private readonly ITenantContext _tenant;

    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant)
        : this((DbContextOptions)options, tenant)
    {
    }

    protected AppDbContext(DbContextOptions options, ITenantContext tenant)
        : base(options)
    {
        _tenant = tenant;
    }

    public DbSet<Company> Companies => Set<Company>();

    public DbSet<User> Users => Set<User>();

    public DbSet<UserSession> UserSessions => Set<UserSession>();

    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();

    public DbSet<Idempotency.IdempotencyKey> IdempotencyKeys => Set<Idempotency.IdempotencyKey>();

    /// <summary>Used by the tenant query filter. Throws when there is no tenant, so a tenant query never returns every company's rows.</summary>
    internal Guid CurrentCompanyId => _tenant.CompanyId ?? throw new TenantContextMissingException();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        TenantQueryFilterConvention.Apply(modelBuilder, this);

        // Users are tenant rows whose company is null for the Super Admin, so they cannot be ITenantOwned; they get the same
        // fail-closed filter. Sign-in, recovery and platform services read them through allow-listed unfiltered queries (TS-002).
        modelBuilder.Entity<User>().HasQueryFilter(u => u.CompanyId == CurrentCompanyId);
    }
}
