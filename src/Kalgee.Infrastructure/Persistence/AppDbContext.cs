using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Access;
using Kalgee.Domain.Alerts;
using Kalgee.Domain.Approvals;
using Kalgee.Domain.Audit;
using Kalgee.Domain.Billing;
using Kalgee.Domain.Companies;
using Kalgee.Domain.CompanySetup;
using Kalgee.Domain.Files;
using Kalgee.Domain.Importing;
using Kalgee.Domain.Masters;
using Kalgee.Domain.Notifications;
using Kalgee.Domain.Platform;
using Kalgee.Domain.Products;
using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Sales;
using Kalgee.Domain.Secrets;
using Kalgee.Domain.Stock;
using Kalgee.Domain.StockMasters;
using Kalgee.Domain.Subscriptions;
using Kalgee.Domain.Tax;
using Kalgee.Domain.Usage;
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

    public Task LockCompanyLimitsAsync(Guid companyId, CancellationToken cancellationToken) =>
        LockAsync($"company-limits:{companyId}", cancellationToken);

    public Task LockCompanyBillingAsync(Guid companyId, CancellationToken cancellationToken) =>
        LockAsync($"company-billing:{companyId}", cancellationToken);

    public Task LockGlobalCategoriesAsync(CancellationToken cancellationToken) =>
        LockAsync("global-categories", cancellationToken);

    public Task LockCompanyUnitsAsync(Guid companyId, CancellationToken cancellationToken) =>
        LockAsync($"company-units:{companyId}", cancellationToken);

    public Task LockCompanyCategoriesAsync(Guid companyId, CancellationToken cancellationToken) =>
        LockAsync($"company-categories:{companyId}", cancellationToken);

    public Task LockImportJobAsync(Guid jobId, CancellationToken cancellationToken) =>
        LockAsync(ImportLockName(jobId), cancellationToken);

    public async Task<bool> TryLockImportJobAsync(Guid jobId, CancellationToken cancellationToken)
    {
        RequireTransaction();
        var key = ImportLockName(jobId);
        var locked = await Database
            .SqlQuery<bool>($"select pg_try_advisory_xact_lock(hashtextextended({key}, 0)) as \"Value\"")
            .ToListAsync(cancellationToken);
        return locked[0];
    }

    public async Task<IReadOnlyList<Guid>> LockStockItemsAsync(Guid companyId, IReadOnlyCollection<Guid> stockItemIds, CancellationToken cancellationToken)
    {
        RequireTransaction();
        var ids = stockItemIds.ToArray();
        await Database.ExecuteSqlAsync($"set local lock_timeout = '5s'", cancellationToken);
        // In id order, so two postings of the same items always lock them in the same order and cannot deadlock (TS-017).
        return await Database
            .SqlQuery<Guid>($"select id as \"Value\" from stock_items where company_id = {companyId} and id = any({ids}) order by id for update")
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> LockSalesInvoiceAsync(Guid companyId, Guid salesInvoiceId, CancellationToken cancellationToken)
    {
        RequireTransaction();
        await Database.ExecuteSqlAsync($"set local lock_timeout = '5s'", cancellationToken);
        var locked = await Database
            .SqlQuery<Guid>($"select id as \"Value\" from sales_invoices where company_id = {companyId} and id = {salesInvoiceId} for update")
            .ToListAsync(cancellationToken);
        return locked.Count > 0;
    }

    public async Task<int> LockSalesInvoicesAsync(Guid companyId, IReadOnlyCollection<Guid> salesInvoiceIds, CancellationToken cancellationToken)
    {
        RequireTransaction();
        var ids = salesInvoiceIds.ToArray();
        await Database.ExecuteSqlAsync($"set local lock_timeout = '5s'", cancellationToken);
        // In id order, so two requests over the same invoices always lock them in the same order and cannot deadlock (TS-032).
        var locked = await Database
            .SqlQuery<Guid>($"select id as \"Value\" from sales_invoices where company_id = {companyId} and id = any({ids}) order by id for update")
            .ToListAsync(cancellationToken);
        return locked.Count;
    }

    public async Task<bool> LockDeliveryChallanAsync(Guid companyId, Guid deliveryChallanId, CancellationToken cancellationToken)
    {
        RequireTransaction();
        await Database.ExecuteSqlAsync($"set local lock_timeout = '5s'", cancellationToken);
        var locked = await Database
            .SqlQuery<Guid>($"select id as \"Value\" from delivery_challans where company_id = {companyId} and id = {deliveryChallanId} for update")
            .ToListAsync(cancellationToken);
        return locked.Count > 0;
    }

    public async Task<bool> LockCustomerReceiptAsync(Guid companyId, Guid customerReceiptId, CancellationToken cancellationToken)
    {
        RequireTransaction();
        await Database.ExecuteSqlAsync($"set local lock_timeout = '5s'", cancellationToken);
        var locked = await Database
            .SqlQuery<Guid>($"select id as \"Value\" from customer_receipts where company_id = {companyId} and id = {customerReceiptId} for update")
            .ToListAsync(cancellationToken);
        return locked.Count > 0;
    }

    public async Task LockSyncClientAsync(Guid companyId, Guid clientId, CancellationToken cancellationToken)
    {
        RequireTransaction();
        await Database.ExecuteSqlAsync($"set local lock_timeout = '5s'", cancellationToken);
        await Database.ExecuteSqlAsync($"select pg_advisory_xact_lock(hashtextextended({"sync-client:" + companyId + ":" + clientId}, 0))", cancellationToken);
    }

    public async Task<bool> LockPurchaseOrderAsync(Guid companyId, Guid purchaseOrderId, CancellationToken cancellationToken)
    {
        RequireTransaction();
        await Database.ExecuteSqlAsync($"set local lock_timeout = '5s'", cancellationToken);
        var locked = await Database
            .SqlQuery<Guid>($"select id as \"Value\" from purchase_orders where company_id = {companyId} and id = {purchaseOrderId} for update")
            .ToListAsync(cancellationToken);
        return locked.Count > 0;
    }

    public async Task<int> LockPurchaseBillsAsync(Guid companyId, IReadOnlyCollection<Guid> purchaseBillIds, CancellationToken cancellationToken)
    {
        RequireTransaction();
        var ids = purchaseBillIds.ToArray();
        await Database.ExecuteSqlAsync($"set local lock_timeout = '5s'", cancellationToken);
        // In id order, so two requests over the same bills always lock them in the same order and cannot deadlock (TS-025 shared rules).
        var locked = await Database
            .SqlQuery<Guid>($"select id as \"Value\" from purchase_bills where company_id = {companyId} and id = any({ids}) order by id for update")
            .ToListAsync(cancellationToken);
        return locked.Count;
    }

    public async Task<bool> LockSupplierPaymentAsync(Guid companyId, Guid supplierPaymentId, CancellationToken cancellationToken)
    {
        RequireTransaction();
        await Database.ExecuteSqlAsync($"set local lock_timeout = '5s'", cancellationToken);
        var locked = await Database
            .SqlQuery<Guid>($"select id as \"Value\" from supplier_payments where company_id = {companyId} and id = {supplierPaymentId} for update")
            .ToListAsync(cancellationToken);
        return locked.Count > 0;
    }

    private static string ImportLockName(Guid jobId) => $"kalgee:import:{jobId}";

    public async Task<int> NextDocumentNumberAsync(string scope, string financialYear, DateTimeOffset now, CancellationToken cancellationToken)
    {
        RequireTransaction();
        // An upsert, so the first number of a year needs no separate step; it locks the row either way.
        var numbers = await Database
            .SqlQuery<int>($"""
                insert into document_sequences (id, scope, financial_year, last_number, created_at, updated_at)
                values ({Guid.CreateVersion7()}, {scope}, {financialYear}, 1, {now}, {now})
                on conflict (scope, financial_year) do update
                set last_number = document_sequences.last_number + 1, updated_at = excluded.updated_at
                returning last_number as "Value"
                """)
            .ToListAsync(cancellationToken);
        return numbers[0];
    }

    private Task<int> LockAsync(string key, CancellationToken cancellationToken)
    {
        RequireTransaction();
        return Database.ExecuteSqlAsync($"select pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
    }

    private void RequireTransaction()
    {
        if (Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("This lock needs a transaction.");
        }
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

    public DbSet<CompanySettings> CompanySettings => Set<CompanySettings>();

    public DbSet<MasterConfigurationEntry> MasterConfiguration => Set<MasterConfigurationEntry>();

    public DbSet<Unit> Units => Set<Unit>();

    public DbSet<UnitConversion> UnitConversions => Set<UnitConversion>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Brand> Brands => Set<Brand>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<ProductImage> ProductImages => Set<ProductImage>();

    public DbSet<ProductCompliance> ProductCompliances => Set<ProductCompliance>();

    public DbSet<StockItem> StockItems => Set<StockItem>();

    public DbSet<InventoryLot> InventoryLots => Set<InventoryLot>();

    public DbSet<StockBatch> StockBatches => Set<StockBatch>();

    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();

    public DbSet<RawMaterial> RawMaterials => Set<RawMaterial>();

    public DbSet<PackingItem> PackingItems => Set<PackingItem>();

    public DbSet<Label> Labels => Set<Label>();

    public DbSet<PriceHistoryEntry> PriceHistory => Set<PriceHistoryEntry>();

    public DbSet<StockAlert> Alerts => Set<StockAlert>();

    public DbSet<ApprovalRequest> ApprovalRequests => Set<ApprovalRequest>();

    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();

    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();

    public DbSet<GoodsReceipt> GoodsReceipts => Set<GoodsReceipt>();

    public DbSet<GoodsReceiptLine> GoodsReceiptLines => Set<GoodsReceiptLine>();

    public DbSet<GoodsReceiptPhoto> GoodsReceiptPhotos => Set<GoodsReceiptPhoto>();

    public DbSet<PurchaseBill> PurchaseBills => Set<PurchaseBill>();

    public DbSet<PurchaseBillLine> PurchaseBillLines => Set<PurchaseBillLine>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<SalesInvoice> SalesInvoices => Set<SalesInvoice>();

    public DbSet<SalesInvoiceLine> SalesInvoiceLines => Set<SalesInvoiceLine>();

    public DbSet<SalesInvoiceCharge> SalesInvoiceCharges => Set<SalesInvoiceCharge>();

    public DbSet<InvoiceShareLink> InvoiceShareLinks => Set<InvoiceShareLink>();

    public Task LockInvoiceEmailsAsync(Guid companyId, CancellationToken cancellationToken) =>
        Database.ExecuteSqlAsync($"select pg_advisory_xact_lock(hashtextextended({"invoice-email:" + companyId}, 0))", cancellationToken);

    public DbSet<DebitNote> DebitNotes => Set<DebitNote>();

    public DbSet<DebitNoteLine> DebitNoteLines => Set<DebitNoteLine>();

    public DbSet<SupplierPayment> SupplierPayments => Set<SupplierPayment>();

    public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>();

    public DbSet<CreditNote> CreditNotes => Set<CreditNote>();

    public DbSet<CreditNoteLine> CreditNoteLines => Set<CreditNoteLine>();

    public DbSet<DeliveryChallan> DeliveryChallans => Set<DeliveryChallan>();

    public DbSet<DeliveryChallanLine> DeliveryChallanLines => Set<DeliveryChallanLine>();

    public DbSet<CustomerReceipt> CustomerReceipts => Set<CustomerReceipt>();

    public DbSet<ReceiptAllocation> ReceiptAllocations => Set<ReceiptAllocation>();

    public DbSet<Supplier> Suppliers => Set<Supplier>();

    public DbSet<TaxSystem> TaxSystems => Set<TaxSystem>();

    public DbSet<TaxRate> TaxRates => Set<TaxRate>();

    public DbSet<HsnCode> HsnCodes => Set<HsnCode>();

    public DbSet<CompanyTaxDefaults> CompanyTaxDefaults => Set<CompanyTaxDefaults>();

    public DbSet<TaxRateChange> TaxRateChanges => Set<TaxRateChange>();

    public DbSet<ImportJob> ImportJobs => Set<ImportJob>();

    public DbSet<ImportRow> ImportRows => Set<ImportRow>();

    public DbSet<AuditLogEntry> AuditLog => Set<AuditLogEntry>();

    public DbSet<StoredFile> Files => Set<StoredFile>();

    public DbSet<Plan> Plans => Set<Plan>();

    public DbSet<Subscription> Subscriptions => Set<Subscription>();

    public DbSet<SubscriptionEvent> SubscriptionEvents => Set<SubscriptionEvent>();

    public DbSet<Jobs.JobRun> JobRuns => Set<Jobs.JobRun>();

    public DbSet<UsageCounter> UsageCounters => Set<UsageCounter>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();

    public DbSet<PlatformSetting> PlatformSettings => Set<PlatformSetting>();

    public DbSet<SubscriptionInvoice> SubscriptionInvoices => Set<SubscriptionInvoice>();

    public DbSet<SubscriptionPayment> SubscriptionPayments => Set<SubscriptionPayment>();

    public DbSet<SecretValue> SecretValues => Set<SecretValue>();

    public DbSet<WebhookEvent> WebhookEvents => Set<WebhookEvent>();

    public DbSet<Announcement> Announcements => Set<Announcement>();

    public DbSet<AnnouncementDismissal> AnnouncementDismissals => Set<AnnouncementDismissal>();

    public DbSet<ComplianceProfile> ComplianceProfiles => Set<ComplianceProfile>();

    public DbSet<GlobalCategory> GlobalCategories => Set<GlobalCategory>();

    public DbSet<OffboardingRequest> OffboardingRequests => Set<OffboardingRequest>();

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
        // The usage counters are written by the flush, which has no tenant.
        modelBuilder.Entity<UsageCounter>().HasQueryFilter(c => c.CompanyId == CurrentCompanyId);
        // Notifications are written by jobs and platform actions.
        modelBuilder.Entity<Notification>().HasQueryFilter(n => n.CompanyId == CurrentCompanyId);
        modelBuilder.Entity<NotificationPreference>().HasQueryFilter(p => p.CompanyId == CurrentCompanyId);
        // Invoices and payments are written by the Super Admin and the jobs; the company reads its own through this filter.
        modelBuilder.Entity<SubscriptionInvoice>().HasQueryFilter(i => i.CompanyId == CurrentCompanyId);
        modelBuilder.Entity<SubscriptionPayment>().HasQueryFilter(p => p.CompanyId == CurrentCompanyId);
    }
}
