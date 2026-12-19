using FluentValidation;

using Kalgee.Application.Access;
using Kalgee.Application.Alerts;
using Kalgee.Application.Approvals;
using Kalgee.Application.Audit;
using Kalgee.Application.Auth;
using Kalgee.Application.Auth.Dtos;
using Kalgee.Application.Barcodes;
using Kalgee.Application.Billing;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Idempotency;
using Kalgee.Application.Companies;
using Kalgee.Application.CompanySetup;
using Kalgee.Application.Devices;
using Kalgee.Application.Files;
using Kalgee.Application.Imports;
using Kalgee.Application.Limits;
using Kalgee.Application.Masters;
using Kalgee.Application.Masters.Imports;
using Kalgee.Application.Notifications;
using Kalgee.Application.Platform;
using Kalgee.Application.Platform.Offboarding;
using Kalgee.Application.Products;
using Kalgee.Application.Products.Imports;
using Kalgee.Application.Profile;
using Kalgee.Application.Purchasing;
using Kalgee.Application.Reference;
using Kalgee.Application.Sales;
using Kalgee.Application.Secrets;
using Kalgee.Application.Staff;
using Kalgee.Application.Stock;
using Kalgee.Application.StockMasters;
using Kalgee.Application.Subscriptions;
using Kalgee.Application.Tax;
using Kalgee.Application.Users;
using Kalgee.Domain.CompanySetup;
using Kalgee.Infrastructure.Barcodes;
using Kalgee.Infrastructure.Email;
using Kalgee.Infrastructure.Files;
using Kalgee.Infrastructure.Idempotency;
using Kalgee.Infrastructure.Imports;
using Kalgee.Infrastructure.Jobs;
using Kalgee.Infrastructure.Offboarding;
using Kalgee.Infrastructure.Pdf;
using Kalgee.Infrastructure.Persistence;
using Kalgee.Infrastructure.Persistence.Interceptors;
using Kalgee.Infrastructure.Razorpay;
using Kalgee.Infrastructure.Security;
using Kalgee.Infrastructure.Seed;
using Kalgee.Infrastructure.Spreadsheets;
using Kalgee.Infrastructure.Usage;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Kalgee.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    public const string MigrationsAssembly = "Kalgee.Migrations";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<RequestContext>();
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<RequestContext>());
        services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<RequestContext>());

        services.AddScoped<AuditColumnsInterceptor>();
        services.AddScoped<TenantGuardInterceptor>();
        services.AddScoped<AuditInterceptor>();
        services.AddDbContext<AppDbContext>(ConfigureDbContext);
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        services.Configure<IdempotencyOptions>(configuration.GetSection(IdempotencyOptions.SectionName));
        services.AddScoped<IIdempotencyStore, IdempotencyStore>();
        services.AddHostedService<IdempotencyCleanupService>();
        AddAuth(services, configuration);
        AddAccess(services, configuration);
        AddCompanies(services);
        AddCompanySetup(services);
        AddProducts(services);
        AddStock(services);
        AddImports(services);
        AddSubscriptions(services);
        AddNotifications(services);
        AddBilling(services, configuration);
        AddOffboarding(services);
        services.AddSingleton<UsageMeter>();
        services.AddSingleton<UsageFlushService>();
        services.AddHostedService(sp => sp.GetRequiredService<UsageFlushService>());
        return services;
    }

    /// <summary>Companies, the Company Admin, 'login as', usage and reference data (TS-005, TS-006).</summary>
    private static void AddCompanies(IServiceCollection services)
    {
        services.AddScoped<CompanyService>();
        services.AddScoped<CompanyStatusService>();
        services.AddScoped<CompanyAdminService>();
        services.AddScoped<ImpersonationService>();
        services.AddScoped<UsageService>();
        services.AddScoped<ReferenceDataService>();

        services.AddScoped<IValidator<CompanyCreateRequest>, CompanyCreateRequestValidator>();
        services.AddScoped<IValidator<CompanyUpdateRequest>, CompanyUpdateRequestValidator>();
        services.AddScoped<IValidator<CompanyStatusChangeRequest>, CompanyStatusChangeRequestValidator>();
        services.AddScoped<IValidator<CompanyAdminCreateRequest>, CompanyAdminCreateRequestValidator>();
        services.AddScoped<IValidator<CompanyAdminUpdateRequest>, CompanyAdminUpdateRequestValidator>();
        services.AddScoped<IValidator<ImpersonationStartRequest>, ImpersonationStartRequestValidator>();
    }

    /// <summary>Company settings and the catalogue masters (TS-012, TS-013).</summary>
    private static void AddCompanySetup(IServiceCollection services)
    {
        services.AddScoped<CompanyProfileService>();
        services.AddScoped<CompanySettingsService>();
        services.AddSingleton<IIdleTimeoutCache, MemoryIdleTimeoutCache>();
        services.AddScoped<IIdleTimeoutResolver, IdleTimeoutResolver>();
        services.AddScoped<UnitService>();
        services.AddScoped<CategoryService>();
        services.AddScoped<BrandService>();
        services.AddScoped<SupplierService>();
        services.AddScoped<TaxMasterService>();
        services.AddScoped<CompanyTaxDefaultsService>();
        services.AddScoped<TaxRateChangeService>();
        services.AddScoped<PlaceOfSupplyService>();
        services.AddScoped<MasterConfigurationService>();
        services.AddScoped<IFeatureGate, FeatureGate>();
        services.AddScoped<MySubscriptionService>();
        foreach (var feature in new[] { FeatureCode.Whatsapp, FeatureCode.Sms, FeatureCode.Email })
        {
            services.AddSingleton<IFeatureKeyValidator>(new FeatureKeyValidator(feature));
        }

        services.AddSingleton<IFeatureKeyValidator, StoreRazorpayKeyValidator>();

        services.AddScoped<IValidator<CompanyProfileUpdateRequest>, CompanyProfileUpdateRequestValidator>();
        services.AddScoped<IValidator<CompanySettingsUpdateRequest>, CompanySettingsUpdateRequestValidator>();
        services.AddScoped<IValidator<MasterConfigurationFeatureUpdateRequest>, MasterConfigurationFeatureUpdateRequestValidator>();

        services.AddScoped<IValidator<UnitWriteRequest>, UnitWriteRequestValidator>();
        services.AddScoped<IValidator<UnitUpdateRequest>, UnitUpdateRequestValidator>();
        services.AddScoped<IValidator<UnitConversionWriteRequest>, UnitConversionWriteRequestValidator>();
        services.AddScoped<IValidator<CategoryWriteRequest>, CategoryWriteRequestValidator>();
        services.AddScoped<IValidator<CategoryUpdateRequest>, CategoryUpdateRequestValidator>();
        services.AddScoped<IValidator<BrandWriteRequest>, BrandWriteRequestValidator>();
        services.AddScoped<IValidator<BrandUpdateRequest>, BrandUpdateRequestValidator>();
        services.AddScoped<IValidator<SupplierWriteRequest>, SupplierWriteRequestValidator>();
        services.AddScoped<IValidator<SupplierUpdateRequest>, SupplierUpdateRequestValidator>();
        services.AddScoped<IValidator<CompanyTaxDefaultsUpdateRequest>, CompanyTaxDefaultsUpdateRequestValidator>();
        services.AddScoped<IValidator<PlaceOfSupplyRequest>, PlaceOfSupplyRequestValidator>();
    }

    /// <summary>Products, their images and tax rates (TS-016).</summary>
    private static void AddProducts(IServiceCollection services)
    {
        services.AddScoped<IProductTaxRates, ProductTaxRates>();
        services.AddScoped<ProductTaxService>();
        services.AddScoped<ProductQueryService>();
        services.AddScoped<ProductService>();
        services.AddScoped<ProductImageService>();
        services.AddSingleton<IImageProcessor, SkiaImageProcessor>();
        services.AddSingleton<IBarcodeRenderer, ZxingBarcodeRenderer>();
        services.AddSingleton<ILabelSheetRenderer, LabelSheetPdfRenderer>();
        services.AddScoped<BarcodeService>();
        services.AddScoped<LabelSheetService>();
        services.AddScoped<IValidator<BarcodeLabelRequest>, BarcodeLabelRequestValidator>();
        services.AddScoped<ImageRenditionService>();

        services.AddScoped<IValidator<ProductWriteRequest>, ProductWriteRequestValidator>();
        services.AddScoped<IValidator<ProductUpdateRequest>, ProductUpdateRequestValidator>();
        services.AddScoped<IValidator<ProductImagesUpdateRequest>, ProductImagesUpdateRequestValidator>();
        services.AddScoped<IValidator<ApplyTaxDefaultRequest>, ApplyTaxDefaultRequestValidator>();
    }

    /// <summary>The stock engine, opening stock, adjustments and approvals (TS-017).</summary>
    private static void AddStock(IServiceCollection services)
    {
        services.AddScoped<StockPostingService>();
        services.AddScoped<StockQueryService>();
        services.AddScoped<OpeningStockService>();
        services.AddScoped<AdjustmentService>();
        services.AddScoped<ApprovalService>();
        services.AddScoped<DocumentNumberService>();
        services.AddScoped<PurchaseOrderService>();
        services.AddScoped<PurchaseOrderQueryService>();
        services.AddScoped<IValidator<PurchaseOrderRequest>, PurchaseOrderRequestValidator>();
        services.AddScoped<IValidator<PurchaseOrderUpdateRequest>, PurchaseOrderUpdateRequestValidator>();
        services.AddScoped<GoodsReceiptService>();
        services.AddScoped<GoodsReceiptQueryService>();
        services.AddScoped<IValidator<GoodsReceiptRequest>, GoodsReceiptRequestValidator>();
        services.AddScoped<IValidator<FileIdListRequest>, FileIdListRequestValidator>();
        services.AddScoped<PurchaseBillService>();
        services.AddScoped<PurchaseBillQueryService>();
        services.AddScoped<IValidator<PurchaseBillRequest>, PurchaseBillRequestValidator>();
        services.AddScoped<IValidator<BillAttachmentRequest>, BillAttachmentRequestValidator>();
        services.AddScoped<DebitNoteService>();
        services.AddScoped<DebitNoteQueryService>();
        services.AddScoped<IValidator<DebitNoteRequest>, DebitNoteRequestValidator>();
        services.AddScoped<SupplierPaymentService>();
        services.AddScoped<SupplierPaymentQueryService>();
        services.AddScoped<IValidator<SupplierPaymentRequest>, SupplierPaymentRequestValidator>();
        services.AddScoped<IValidator<AllocationRequest>, AllocationRequestValidator>();
        services.AddScoped<SupplierLedgerService>();
        services.AddScoped<PurchaseBillPdfService>();
        services.AddSingleton<IPurchaseBillPdfRenderer, PurchaseBillPdfRenderer>();
        services.AddScoped<CustomerService>();
        services.AddScoped<CustomerQueryService>();
        services.AddScoped<IValidator<CustomerWriteRequest>, CustomerWriteRequestValidator>();
        services.AddScoped<IValidator<CustomerUpdateRequest>, CustomerUpdateRequestValidator>();
        services.AddScoped<SellableProductQueryService>();
        services.AddScoped<SalesInvoiceService>();
        services.AddScoped<SalesInvoiceQueryService>();
        services.AddOptions<ShareOptions>()
            .BindConfiguration(ShareOptions.SectionName)
            .Validate(
                o => o.PublicBaseUrl is { IsAbsoluteUri: true, Scheme: "http" or "https" },
                "Share:PublicBaseUrl must be the absolute URL under which the API is reached (used in shared invoice links).")
            .Validate<IHostEnvironment>(
                (o, environment) => environment.IsDevelopment() || o.PublicBaseUrl?.Scheme == Uri.UriSchemeHttps,
                "Share:PublicBaseUrl must be an https URL outside Development: a shared link carries its token.")
            .ValidateOnStart();
        services.AddSingleton<ISalesDocumentRenderer, SalesDocumentPdfRenderer>();
        services.AddScoped<SalesInvoiceDocumentService>();
        services.AddScoped<InvoiceShareService>();
        services.AddScoped<SharedInvoiceLookup>();
        services.AddScoped<SharedInvoiceService>();
        services.AddScoped<IValidator<InvoiceShareLinkCreate>, InvoiceShareLinkCreateValidator>();
        services.AddScoped<IValidator<InvoiceEmailRequest>, InvoiceEmailRequestValidator>();
        services.AddScoped<IValidator<SalesInvoiceRequest>, SalesInvoiceRequestValidator>();
        services.AddScoped<IValidator<CancelSalesInvoiceRequest>, CancelSalesInvoiceRequestValidator>();
        services.AddScoped<CustomerReceiptService>();
        services.AddScoped<CustomerReceiptQueryService>();
        services.AddScoped<IValidator<CustomerReceiptRequest>, CustomerReceiptRequestValidator>();
        services.AddScoped<IValidator<ReceiptAllocationRequest>, ReceiptAllocationRequestValidator>();
        services.AddScoped<CustomerLedgerService>();
        services.AddScoped<SalesTurnoverService>();
        services.AddScoped<SalesSyncService>();
        services.AddScoped<CreditNoteService>();
        services.AddScoped<CreditNoteQueryService>();
        services.AddScoped<IValidator<CreditNoteRequest>, CreditNoteRequestValidator>();
        services.AddScoped<DeliveryChallanService>();
        services.AddScoped<DeliveryChallanQueryService>();
        services.AddScoped<IValidator<DeliveryChallanRequest>, DeliveryChallanRequestValidator>();
        services.AddScoped<IValidator<ChallanReturnRequest>, ChallanReturnRequestValidator>();
        services.AddScoped<SalesTaxSummaryService>();
        services.AddScoped<IHsnRequirement, NoSixDigitHsnRequirement>();
        services.AddScoped<IValidator<SalesSyncRequest>, SalesSyncRequestValidator>();
        services.AddScoped<PriceHistoryService>();
        services.AddScoped<IPriceHistoryWriter>(sp => sp.GetRequiredService<PriceHistoryService>());
        services.AddScoped<RawMaterialService>();
        services.AddScoped<PackingItemService>();
        services.AddScoped<LabelService>();
        services.AddScoped<StockReceiptService>();
        services.AddScoped<WastageService>();
        services.AddScoped<StockThresholdService>();
        services.AddScoped<ValuationService>();
        services.AddScoped<ExpiryQueryService>();
        services.AddScoped<AlertService>();
        services.AddScoped<IScheduledJob, StockAlertJob>();
        services.AddScoped<IValidator<RawMaterialWriteRequest>, RawMaterialWriteRequestValidator>();
        services.AddScoped<IValidator<RawMaterialUpdateRequest>, RawMaterialUpdateRequestValidator>();
        services.AddScoped<IValidator<PackingItemWriteRequest>, PackingItemWriteRequestValidator>();
        services.AddScoped<IValidator<PackingItemUpdateRequest>, PackingItemUpdateRequestValidator>();
        services.AddScoped<IValidator<LabelWriteRequest>, LabelWriteRequestValidator>();
        services.AddScoped<IValidator<LabelUpdateRequest>, LabelUpdateRequestValidator>();
        services.AddScoped<IValidator<StockReceiptRequest>, StockReceiptRequestValidator>();
        services.AddScoped<IValidator<WastageRequest>, WastageRequestValidator>();
        services.AddScoped<IValidator<StockThresholdsUpdate>, StockThresholdsUpdateValidator>();
        services.AddScoped<IValidator<OpeningStockRequest>, OpeningStockRequestValidator>();
        services.AddScoped<IValidator<StockAdjustmentRequest>, StockAdjustmentRequestValidator>();
        services.AddScoped<IValidator<ApprovalDecision>, ApprovalDecisionValidator>();
    }

    /// <summary>Import and export of the masters (TS-015).</summary>
    private static void AddImports(IServiceCollection services)
    {
        services.AddScoped<IImportDefinition, CategoryImportDefinition>();
        services.AddScoped<IImportDefinition, BrandImportDefinition>();
        services.AddScoped<IImportDefinition, UnitImportDefinition>();
        services.AddScoped<IImportDefinition, SupplierImportDefinition>();
        services.AddScoped<IImportDefinition, ProductImportDefinition>();
        services.AddScoped<ImportDefinitionRegistry>();
        services.AddScoped<ImportRowRunner>();
        services.AddScoped<ImportService>();
        services.AddScoped<ImportProcessor>();
        services.AddScoped<ImportMaintenance>();
        services.AddScoped<ExportService>();
        services.AddScoped<IScheduledJob, ImportCleanupJob>();
        services.AddSingleton<ISpreadsheetReader, SpreadsheetReader>();
        services.AddSingleton<ISpreadsheetWriter, SpreadsheetWriter>();
        services.AddSingleton<ImportRunner>();
        services.AddSingleton<ChannelImportDispatcher>();
        services.AddSingleton<IImportDispatcher>(sp => sp.GetRequiredService<ChannelImportDispatcher>());
        services.AddHostedService<ImportWorker>();
        services.AddScoped<IValidator<ImportRowFixRequest>, ImportRowFixRequestValidator>();
    }

    /// <summary>Notifications, email preferences and the reminder job (TS-009).</summary>
    private static void AddNotifications(IServiceCollection services)
    {
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<NotificationInboxService>();
        services.AddScoped<IScheduledJob, SubscriptionReminderJob>();
        services.AddScoped<IValidator<NotificationPreferencesDto>, NotificationPreferencesValidator>();
    }

    /// <summary>Plans, subscriptions and the job runner (TS-008).</summary>
    private static void AddSubscriptions(IServiceCollection services)
    {
        services.AddScoped<RevenueReader>();
        services.AddScoped<DashboardService>();
        services.AddScoped<ReportService>();
        services.AddScoped<AnnouncementService>();
        services.AddScoped<GlobalCategoryService>();
        services.AddScoped<IValidator<AnnouncementWriteRequest>, AnnouncementWriteRequestValidator>();
        services.AddScoped<IValidator<AnnouncementUpdateRequest>, AnnouncementUpdateRequestValidator>();
        services.AddScoped<IValidator<GlobalCategoryWriteRequest>, GlobalCategoryWriteRequestValidator>();
        services.AddScoped<IValidator<GlobalCategoryUpdateRequest>, GlobalCategoryUpdateRequestValidator>();

        services.AddScoped<PlanService>();
        services.AddScoped<SubscriptionService>();
        services.AddScoped<IScheduledJob, SubscriptionExpiryJob>();
        services.AddSingleton<JobRunner>();
        services.AddHostedService<JobSchedulerService>();

        services.AddScoped<IValidator<PlanWriteRequest>, PlanWriteRequestValidator>();
        services.AddScoped<IValidator<PlanUpdateRequest>, PlanUpdateRequestValidator>();
        services.AddScoped<IValidator<SubscriptionActionRequest>, SubscriptionActionRequestValidator>();
    }

    /// <summary>Platform settings and secrets, subscription invoices, payments and the renewal invoice job (TS-010, TS-011, TS-022).</summary>
    private static void AddBilling(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SecretsOptions>(configuration.GetSection(SecretsOptions.SectionName));
        services.AddScoped<ISecretStore, SecretStore>();
        services.AddSingleton<ISavedSmtpSettings, SavedSmtpSettings>();
        services.AddSingleton<IInvoicePdfRenderer, InvoicePdfRenderer>();
        services.AddScoped<PlatformSettingsService>();
        services.AddScoped<InvoiceService>();
        services.AddScoped<PaymentService>();
        services.AddScoped<RazorpayOrderService>();
        services.AddScoped<RazorpayWebhookService>();
        RazorpayGateway.AddRazorpay(services);
        services.AddScoped<IScheduledJob, RenewalInvoiceJob>();

        services.AddScoped<IValidator<PlatformSettingsUpdateRequest>, PlatformSettingsUpdateRequestValidator>();
        services.AddScoped<IValidator<IssueInvoiceRequest>, IssueInvoiceRequestValidator>();
        services.AddScoped<IValidator<ManualPaymentRequest>, ManualPaymentRequestValidator>();
    }

    /// <summary>Company offboarding: the export and the retention deletion, in this order (TS-011 step 8).</summary>
    private static void AddOffboarding(IServiceCollection services)
    {
        services.AddScoped<OffboardingService>();
        services.AddScoped<ICompanyExportReader, CompanyExportReader>();
        services.AddScoped<ICompanyPurger, CompanyPurger>();
        services.AddScoped<IScheduledJob, OffboardingExportJob>();
        services.AddScoped<IScheduledJob, OffboardingDeletionJob>();
        services.AddScoped<IValidator<OffboardingStartRequest>, OffboardingStartRequestValidator>();
    }

    /// <summary>Authentication, sessions, password recovery and email (TS-002).</summary>
    private static void AddAuth(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AuthOptions>()
            .Bind(configuration.GetSection(AuthOptions.SectionName))
            .Validate(o => System.Text.Encoding.UTF8.GetByteCount(o.SigningKey) >= AuthOptions.MinSigningKeyBytes, "Auth:SigningKey must be at least 32 bytes (256 bits). Set it with user-secrets or the secret store.")
            .Validate(o => o.AdminBaseUrl is { IsAbsoluteUri: true }, "Auth:AdminBaseUrl must be the absolute URL of the admin app (used in reset and invite links).")
            .Validate(o => o.IdleTimeoutMinutes >= 1, "Auth:IdleTimeoutMinutes must be 1 or more.")
            .ValidateOnStart();
        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        services.Configure<SuperAdminSeedOptions>(configuration.GetSection(SuperAdminSeedOptions.SectionName));

        services.AddMemoryCache();
        services.AddSingleton<IPasswordHasher, Argon2idPasswordHasher>();
        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddSingleton<IRefreshTokenService, RefreshTokenService>();
        services.AddSingleton<ILoginAttemptTracker, UnknownIdentifierLockout>();
        services.AddSingleton<ISessionCache, MemorySessionCache>();
        services.AddSingleton<SmtpEmailSender>();
        services.AddSingleton<IEmailSender>(sp => sp.GetRequiredService<SmtpEmailSender>());
        services.AddHostedService(sp => sp.GetRequiredService<SmtpEmailSender>());

        services.AddScoped<IAuditWriter, SecurityEventWriter>();
        services.AddScoped<SessionRevoker>();
        services.AddScoped<AuthService>();
        services.AddScoped<SessionService>();
        services.AddScoped<PasswordService>();
        services.AddScoped<DeviceService>();
        services.AddScoped<UserAccountService>();
        services.AddScoped<SuperAdminSeeder>();
        services.AddHostedService<SuperAdminSeedHostedService>();

        services.AddScoped<IValidator<LoginRequest>, LoginRequestValidator>();
        services.AddScoped<IValidator<RefreshRequest>, RefreshRequestValidator>();
        services.AddScoped<IValidator<ForgotPasswordRequest>, ForgotPasswordRequestValidator>();
        services.AddScoped<IValidator<ResetPasswordRequest>, ResetPasswordRequestValidator>();
        services.AddScoped<IValidator<ChangePasswordRequest>, ChangePasswordRequestValidator>();
        services.AddScoped<IValidator<PushTokenRequest>, PushTokenRequestValidator>();
    }

    /// <summary>Roles and permissions, staff, audit trail, profile and files (TS-003, TS-004).</summary>
    private static void AddAccess(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<FileStorageOptions>(configuration.GetSection(FileStorageOptions.SectionName));
        services.AddSingleton<IFileStorage, LocalDiskFileStorage>();
        services.AddScoped<ILimitService, PlanLimitService>();

        services.AddScoped<PermissionService>();
        services.AddScoped<RoleService>();
        services.AddScoped<AdminRoleService>();
        services.AddScoped<StaffService>();
        services.AddScoped<ProfileService>();
        services.AddScoped<FileService>();
        services.AddScoped<IScheduledJob, OrphanFileCleanupJob>();
        services.AddScoped<AuditQueryService>();

        services.AddScoped<IValidator<RoleWriteRequest>, RoleWriteRequestValidator>();
        services.AddScoped<IValidator<RoleUpdateRequest>, RoleUpdateRequestValidator>();
        services.AddScoped<IValidator<StaffCreateRequest>, StaffCreateRequestValidator>();
        services.AddScoped<IValidator<StaffUpdateRequest>, StaffUpdateRequestValidator>();
        services.AddScoped<IValidator<VersionOnlyRequest>, VersionOnlyRequestValidator>();
        services.AddScoped<IValidator<UpdateMeRequest>, UpdateMeRequestValidator>();
    }

    /// <summary>
    /// Npgsql, snake_case names, the migrations assembly, the save interceptors (audit columns, tenant guard, then audit trail) and
    /// the connection interceptors the host registered (the API's database role guard).
    /// </summary>
    public static void ConfigureDbContext(IServiceProvider sp, DbContextOptionsBuilder options)
    {
        ArgumentNullException.ThrowIfNull(sp);
        ArgumentNullException.ThrowIfNull(options);

        var connectionString = sp.GetRequiredService<IConfiguration>().GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is not configured (set ConnectionStrings__Default).");
        options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsAssembly(MigrationsAssembly))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(sp.GetRequiredService<AuditColumnsInterceptor>(), sp.GetRequiredService<TenantGuardInterceptor>(), sp.GetRequiredService<AuditInterceptor>())
            .AddInterceptors(sp.GetServices<IDbConnectionInterceptor>())
            // The failed-command event carries no cause, and some failures are expected (a lost race on a unique index). A failure is
            // still logged at Error by EF Core's save or query event, the exception handler or the background job that ran it.
            .ConfigureWarnings(warnings => warnings.Log((RelationalEventId.CommandError, LogLevel.Debug)));
    }
}
