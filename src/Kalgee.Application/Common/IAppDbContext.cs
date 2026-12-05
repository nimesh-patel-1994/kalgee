using Kalgee.Domain.Access;
using Kalgee.Domain.Audit;
using Kalgee.Domain.Billing;
using Kalgee.Domain.Companies;
using Kalgee.Domain.CompanySetup;
using Kalgee.Domain.Files;
using Kalgee.Domain.Masters;
using Kalgee.Domain.Notifications;
using Kalgee.Domain.Platform;
using Kalgee.Domain.Secrets;
using Kalgee.Domain.Subscriptions;
using Kalgee.Domain.Tax;
using Kalgee.Domain.Usage;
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

    DbSet<UsageCounter> UsageCounters { get; }

    DbSet<Notification> Notifications { get; }

    DbSet<NotificationPreference> NotificationPreferences { get; }

    DbSet<PlatformSetting> PlatformSettings { get; }

    DbSet<SubscriptionInvoice> SubscriptionInvoices { get; }

    DbSet<SubscriptionPayment> SubscriptionPayments { get; }

    /// <summary>Encrypted values; read and written through the secret store only.</summary>
    DbSet<SecretValue> SecretValues { get; }

    /// <summary>Only ever added to.</summary>
    DbSet<WebhookEvent> WebhookEvents { get; }

    DbSet<Announcement> Announcements { get; }

    /// <summary>Only ever added to.</summary>
    DbSet<AnnouncementDismissal> AnnouncementDismissals { get; }

    /// <summary>Seeded reference data.</summary>
    DbSet<ComplianceProfile> ComplianceProfiles { get; }

    DbSet<GlobalCategory> GlobalCategories { get; }

    /// <summary>Platform records, kept after the company's data is deleted.</summary>
    DbSet<OffboardingRequest> OffboardingRequests { get; }

    DbSet<CompanySettings> CompanySettings { get; }

    /// <summary>The switches and non-secret fields of the Master Configuration.</summary>
    DbSet<MasterConfigurationEntry> MasterConfiguration { get; }

    DbSet<Unit> Units { get; }

    DbSet<UnitConversion> UnitConversions { get; }

    /// <summary>For dropping the pending changes of a write that lost a race, before it is run again.</summary>
    ChangeTracker ChangeTracker { get; }

    /// <summary>For the few writes that need an explicit transaction.</summary>
    DatabaseFacade Database { get; }

    /// <summary>Waits for the company's plan-limit lock and holds it until the current transaction ends.</summary>
    Task LockCompanyLimitsAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>Waits for the company's billing lock and holds it until the current transaction ends.</summary>
    Task LockCompanyBillingAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>Waits for the lock of the global category master and holds it until the current transaction ends.</summary>
    Task LockGlobalCategoriesAsync(CancellationToken cancellationToken);

    /// <summary>Waits for the lock of the company's unit conversions and holds it until the current transaction ends.</summary>
    Task LockCompanyUnitsAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>
    /// The next number of a series in a financial year. The series row stays locked until the current transaction ends, and a
    /// rollback gives the number back, so there are no gaps or repeats.
    /// </summary>
    Task<int> NextDocumentNumberAsync(string scope, string financialYear, DateTimeOffset now, CancellationToken cancellationToken);

    EntityEntry<TEntity> Entry<TEntity>(TEntity entity)
        where TEntity : class;

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
