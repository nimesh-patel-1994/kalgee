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

    /// <summary>The own categories of a company.</summary>
    DbSet<Category> Categories { get; }

    DbSet<Brand> Brands { get; }

    DbSet<Product> Products { get; }

    DbSet<ProductImage> ProductImages { get; }

    DbSet<ProductCompliance> ProductCompliances { get; }

    /// <summary>The stock row of each stockable item; its quantity is written by the stock engine only (SD-106).</summary>
    DbSet<StockItem> StockItems { get; }

    DbSet<InventoryLot> InventoryLots { get; }

    DbSet<StockBatch> StockBatches { get; }

    /// <summary>Append-only ledger (TS-017); rows are added by the stock engine only.</summary>
    DbSet<StockMovement> StockMovements { get; }

    DbSet<StockAdjustment> StockAdjustments { get; }

    DbSet<ApprovalRequest> ApprovalRequests { get; }

    DbSet<PurchaseOrder> PurchaseOrders { get; }

    DbSet<PurchaseOrderLine> PurchaseOrderLines { get; }

    DbSet<GoodsReceipt> GoodsReceipts { get; }

    DbSet<GoodsReceiptLine> GoodsReceiptLines { get; }

    DbSet<GoodsReceiptPhoto> GoodsReceiptPhotos { get; }

    DbSet<PurchaseBill> PurchaseBills { get; }

    DbSet<PurchaseBillLine> PurchaseBillLines { get; }

    DbSet<DebitNote> DebitNotes { get; }

    DbSet<DebitNoteLine> DebitNoteLines { get; }

    DbSet<SupplierPayment> SupplierPayments { get; }

    DbSet<PaymentAllocation> PaymentAllocations { get; }

    /// <summary>Locks the purchase bills of the company in id order until the current transaction ends; how many were found.</summary>
    Task<int> LockPurchaseBillsAsync(Guid companyId, IReadOnlyCollection<Guid> purchaseBillIds, CancellationToken cancellationToken);

    /// <summary>Locks a supplier payment of the company until the current transaction ends; false when there is none.</summary>
    Task<bool> LockSupplierPaymentAsync(Guid companyId, Guid supplierPaymentId, CancellationToken cancellationToken);

    /// <summary>Locks a purchase order of the company until the current transaction ends; false when there is none.</summary>
    Task<bool> LockPurchaseOrderAsync(Guid companyId, Guid purchaseOrderId, CancellationToken cancellationToken);

    DbSet<Customer> Customers { get; }

    DbSet<SalesInvoice> SalesInvoices { get; }

    DbSet<SalesInvoiceLine> SalesInvoiceLines { get; }

    DbSet<SalesInvoiceCharge> SalesInvoiceCharges { get; }

    DbSet<InvoiceShareLink> InvoiceShareLinks { get; }

    /// <summary>Holds the company's daily invoice-email count still until the transaction ends.</summary>
    Task LockInvoiceEmailsAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>Locks a sales invoice of the company until the current transaction ends; false when there is none.</summary>
    Task<bool> LockSalesInvoiceAsync(Guid companyId, Guid salesInvoiceId, CancellationToken cancellationToken);

    /// <summary>Locks sales invoices of the company in id order until the current transaction ends; how many were found.</summary>
    Task<int> LockSalesInvoicesAsync(Guid companyId, IReadOnlyCollection<Guid> salesInvoiceIds, CancellationToken cancellationToken);

    /// <summary>Locks a customer receipt of the company until the current transaction ends; false when there is none.</summary>
    Task<bool> LockCustomerReceiptAsync(Guid companyId, Guid customerReceiptId, CancellationToken cancellationToken);

    /// <summary>Holds one offline <c>clientId</c> of the company still until the transaction ends, so a replay waits for the first upload.</summary>
    Task LockSyncClientAsync(Guid companyId, Guid clientId, CancellationToken cancellationToken);

    /// <summary>Locks a delivery challan of the company until the current transaction ends; false when there is none.</summary>
    Task<bool> LockDeliveryChallanAsync(Guid companyId, Guid deliveryChallanId, CancellationToken cancellationToken);

    DbSet<CreditNote> CreditNotes { get; }

    DbSet<CreditNoteLine> CreditNoteLines { get; }

    DbSet<DeliveryChallan> DeliveryChallans { get; }

    DbSet<DeliveryChallanLine> DeliveryChallanLines { get; }

    DbSet<CustomerReceipt> CustomerReceipts { get; }

    DbSet<ReceiptAllocation> ReceiptAllocations { get; }

    DbSet<RawMaterial> RawMaterials { get; }

    DbSet<PackingItem> PackingItems { get; }

    DbSet<Label> Labels { get; }

    /// <summary>Append-only (TS-018 step 5).</summary>
    DbSet<PriceHistoryEntry> PriceHistory { get; }

    /// <summary>Low-stock and expiry alerts, raised by the daily job.</summary>
    DbSet<StockAlert> Alerts { get; }

    DbSet<Supplier> Suppliers { get; }

    /// <summary>Seeded reference data, like the two below.</summary>
    DbSet<TaxSystem> TaxSystems { get; }

    DbSet<TaxRate> TaxRates { get; }

    DbSet<HsnCode> HsnCodes { get; }

    DbSet<CompanyTaxDefaults> CompanyTaxDefaults { get; }

    /// <summary>Only ever added to (TS-014 step 5).</summary>
    DbSet<TaxRateChange> TaxRateChanges { get; }

    DbSet<ImportJob> ImportJobs { get; }

    /// <summary>Staging rows of the import jobs.</summary>
    DbSet<ImportRow> ImportRows { get; }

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

    /// <summary>Waits for the lock of the company's categories and holds it until the current transaction ends.</summary>
    Task LockCompanyCategoriesAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>
    /// TS-017.Q4: locks the company's stock rows of <paramref name="stockItemIds"/> in id order (<c>FOR UPDATE</c>, waiting at most
    /// 5 s, then the database error <c>55P03</c>) until the current transaction ends; returns the ids found.
    /// </summary>
    Task<IReadOnlyList<Guid>> LockStockItemsAsync(Guid companyId, IReadOnlyCollection<Guid> stockItemIds, CancellationToken cancellationToken);

    /// <summary>Waits for the lock of an import job and holds it until the current transaction ends.</summary>
    Task LockImportJobAsync(Guid jobId, CancellationToken cancellationToken);

    /// <summary>Takes the lock of an import job until the current transaction ends; false when another holds it.</summary>
    Task<bool> TryLockImportJobAsync(Guid jobId, CancellationToken cancellationToken);

    /// <summary>
    /// The next number of a series in a financial year. The series row stays locked until the current transaction ends, and a
    /// rollback gives the number back, so there are no gaps or repeats.
    /// </summary>
    Task<int> NextDocumentNumberAsync(string scope, string financialYear, DateTimeOffset now, CancellationToken cancellationToken);

    EntityEntry<TEntity> Entry<TEntity>(TEntity entity)
        where TEntity : class;

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
