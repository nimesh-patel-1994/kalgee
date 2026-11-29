using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Access;
using Kalgee.Domain.Audit;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Files;
using Kalgee.Domain.Subscriptions;
using Kalgee.Domain.Tax;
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

    public DbSet<CompanyStatusChange> CompanyStatusHistory => Set<CompanyStatusChange>();

    public DbSet<GstState> GstStates => Set<GstState>();

    public DbSet<User> Users => Set<User>();

    public DbSet<UserSession> UserSessions => Set<UserSession>();

    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();

    public DbSet<Idempotency.IdempotencyKey> IdempotencyKeys => Set<Idempotency.IdempotencyKey>();

    public DbSet<AppModule> Modules => Set<AppModule>();

    public DbSet<AdminRole> AdminRoles => Set<AdminRole>();

    public DbSet<AdminRolePermission> AdminRolePermissions => Set<AdminRolePermission>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<AuditLogEntry> AuditLog => Set<AuditLogEntry>();

    public DbSet<StoredFile> Files => Set<StoredFile>();

    public DbSet<Plan> Plans => Set<Plan>();

    public DbSet<Subscription> Subscriptions => Set<Subscription>();

    public DbSet<SubscriptionEvent> SubscriptionEvents => Set<SubscriptionEvent>();

    public DbSet<Jobs.JobRun> JobRuns => Set<Jobs.JobRun>();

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
        // The same for audit entries and files, whose company is null for platform rows.
        modelBuilder.Entity<AuditLogEntry>().HasQueryFilter(a => a.CompanyId == CurrentCompanyId);
        modelBuilder.Entity<StoredFile>().HasQueryFilter(f => f.CompanyId == CurrentCompanyId);
        // The status history is written by the Super Admin, who has no tenant, so it is filtered here as well.
        modelBuilder.Entity<CompanyStatusChange>().HasQueryFilter(h => h.CompanyId == CurrentCompanyId);
        // The same for subscriptions and their history, which the Super Admin and the jobs write.
        modelBuilder.Entity<Subscription>().HasQueryFilter(s => s.CompanyId == CurrentCompanyId);
        modelBuilder.Entity<SubscriptionEvent>().HasQueryFilter(e => e.CompanyId == CurrentCompanyId);
    }
}
