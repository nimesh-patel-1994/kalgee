using Kalgee.Application.Auth;
using Kalgee.Application.Billing;
using Kalgee.Application.Companies;
using Kalgee.Application.CompanySetup;
using Kalgee.Application.Files;
using Kalgee.Application.Imports;
using Kalgee.Application.Masters;
using Kalgee.Application.Platform;
using Kalgee.Application.Products;
using Kalgee.Application.Purchasing;
using Kalgee.Application.Stock;
using Kalgee.Application.StockMasters;
using Kalgee.Application.Subscriptions;
using Kalgee.Application.Tax;

namespace Kalgee.Api.Errors;

/// <summary>
/// Machine codes of problem details (<c>urn:kalgee:problem:&lt;code&gt;</c>), defined in one place (SD-107, BE-REV-003).
/// Typed application exceptions carry their own code; these are the codes the handler itself assigns.
/// </summary>
public static class ProblemCodes
{
    public const string TypePrefix = "urn:kalgee:problem:";

    public const string ValidationFailed = "validation-failed";
    public const string MalformedRequest = "malformed-request";
    public const string Unauthenticated = "unauthenticated";
    public const string Forbidden = "forbidden";
    public const string NotFound = "not-found";
    public const string MethodNotAllowed = "method-not-allowed";
    public const string UnsupportedMediaType = "unsupported-media-type";
    public const string PayloadTooLarge = "payload-too-large";
    public const string ConflictVersion = "conflict-version";
    public const string IdempotencyInProgress = "idempotency-in-progress";
    public const string IdempotencyKeyReused = "idempotency-key-reused";
    public const string InternalError = "internal-error";

    // Authentication and sessions (TS-002). The services throw these codes; the API assigns the last three itself.
    public const string InvalidCredentials = AuthProblemCodes.InvalidCredentials;
    public const string LoginLocked = AuthProblemCodes.LoginLocked;
    public const string AccountInactive = AuthProblemCodes.AccountInactive;
    public const string CompanySuspended = AuthProblemCodes.CompanySuspended;
    public const string GstinTaken = CompanyProblemCodes.GstinTaken;
    public const string PanTaken = CompanyProblemCodes.PanTaken;
    public const string CompanyAdminExists = CompanyProblemCodes.CompanyAdminExists;
    public const string InvalidStatusTransition = CompanyProblemCodes.InvalidStatusTransition;
    public const string PlanNameTaken = SubscriptionProblemCodes.PlanNameTaken;
    public const string EcommerceNotInPlanType = SubscriptionProblemCodes.EcommerceNotInPlanType;
    public const string PlanArchived = SubscriptionProblemCodes.PlanArchived;
    public const string SubscriptionExists = SubscriptionProblemCodes.SubscriptionExists;
    public const string InvalidSubscriptionAction = SubscriptionProblemCodes.InvalidSubscriptionAction;
    public const string BillingSettingsMissing = BillingProblemCodes.BillingSettingsMissing;
    public const string SecretStoreNotConfigured = BillingProblemCodes.SecretStoreNotConfigured; // secret-scan:ignore (a problem code name)
    public const string NoSubscription = BillingProblemCodes.NoSubscription;
    public const string InvoiceExists = BillingProblemCodes.InvoiceExists;
    public const string InvoiceNotPayable = BillingProblemCodes.InvoiceNotPayable;
    public const string AmountMismatch = BillingProblemCodes.AmountMismatch;
    public const string OnlinePaymentNotConfigured = BillingProblemCodes.OnlinePaymentNotConfigured;
    public const string InvalidSignature = BillingProblemCodes.InvalidSignature;
    public const string PaymentGatewayError = "payment-gateway-error";
    public const string CategoryNameTaken = CategoryProblemCodes.CategoryNameTaken;
    public const string InvalidParent = CategoryProblemCodes.InvalidParent;
    public const string CategoryInUse = CategoryProblemCodes.CategoryInUse;
    public const string FeatureManagedElsewhere = CompanySetupProblemCodes.FeatureManagedElsewhere;
    public const string EcommerceNotInPlan = CompanySetupProblemCodes.EcommerceNotInPlan;
    public const string UnitCodeTaken = UnitProblemCodes.UnitCodeTaken;
    public const string UnitInUse = UnitProblemCodes.UnitInUse;
    public const string ConversionExists = UnitProblemCodes.ConversionExists;
    public const string InvalidConversion = UnitProblemCodes.InvalidConversion;
    public const string NoConversion = UnitProblemCodes.NoConversion;
    public const string GlobalCategoryReadOnly = CompanyCategoryProblemCodes.GlobalCategoryReadOnly;
    public const string BrandNameTaken = BrandProblemCodes.BrandNameTaken;
    public const string BrandInUse = BrandProblemCodes.BrandInUse;
    public const string SkuTaken = ProductProblemCodes.SkuTaken;
    public const string BarcodeTaken = ProductProblemCodes.BarcodeTaken;
    public const string BarcodeNotEncodable = ProductProblemCodes.BarcodeNotEncodable;
    public const string PriceAboveMrp = ProductProblemCodes.PriceAboveMrp;
    public const string TaxDefaultsNotSet = ProductProblemCodes.TaxDefaultsNotSet;
    public const string UnitLocked = ProductProblemCodes.UnitLocked;
    public const string ProductInUse = ProductProblemCodes.ProductInUse;
    public const string ImageInUse = ProductProblemCodes.ImageInUse;
    public const string InsufficientStock = StockProblemCodes.InsufficientStock;
    public const string StockBusy = StockProblemCodes.StockBusy;
    public const string OpeningStockClosed = StockProblemCodes.OpeningStockClosed;
    public const string HoldingNumberTaken = StockProblemCodes.HoldingNumberTaken;
    public const string ApprovalAlreadyDecided = StockProblemCodes.ApprovalAlreadyDecided;
    public const string ApprovalFailed = StockProblemCodes.ApprovalFailed;
    public const string ItemTypeNotAllowed = StockProblemCodes.ItemTypeNotAllowed;
    public const string CodeTaken = StockMasterProblemCodes.CodeTaken;
    public const string NameTaken = StockMasterProblemCodes.NameTaken;
    public const string LabelExists = StockMasterProblemCodes.LabelExists;
    public const string ImageTooLarge = ImageRenditionService.TooLarge;
    public const string ImageUnreadable = ImageRenditionService.Unreadable;
    public const string SupplierNameTaken = SupplierProblemCodes.SupplierNameTaken;
    public const string SupplierGstinTaken = SupplierProblemCodes.SupplierGstinTaken;
    public const string RateNotInTaxMaster = TaxProblemCodes.RateNotInTaxMaster;
    public const string InvalidTaxSplit = TaxProblemCodes.InvalidTaxSplit;
    public const string TemplateMismatch = ImportProblemCodes.TemplateMismatch;
    public const string ImportEmpty = ImportProblemCodes.ImportEmpty;
    public const string ImportTooManyRows = ImportProblemCodes.ImportTooManyRows;
    public const string FileUnreadable = ImportProblemCodes.FileUnreadable;
    public const string ImportNotEditable = ImportProblemCodes.ImportNotEditable;
    public const string ImportNotReady = ImportProblemCodes.ImportNotReady;
    public const string ImportHasNoValidRows = ImportProblemCodes.ImportHasNoValidRows;
    public const string ExportTooLarge = ImportProblemCodes.ExportTooLarge;
    public const string DuplicateItem = PurchasingProblemCodes.DuplicateItem;
    public const string SupplierInactive = PurchasingProblemCodes.SupplierInactive;
    public const string SupplierRequired = PurchasingProblemCodes.SupplierRequired;
    public const string PoNotEditable = PurchasingProblemCodes.PoNotEditable;
    public const string PoNotCancellable = PurchasingProblemCodes.PoNotCancellable;
    public const string AlertNotOpen = PurchasingProblemCodes.AlertNotOpen;
    public const string PoNotReceivable = PurchasingProblemCodes.PoNotReceivable;
    public const string ReceiptExceedsOpenQuantity = PurchasingProblemCodes.ReceiptExceedsOpenQuantity;
    public const string TooManyPhotos = PurchasingProblemCodes.TooManyPhotos;
    public const string BillNumberTaken = PurchasingProblemCodes.BillNumberTaken;
    public const string GrnSupplierMismatch = PurchasingProblemCodes.GrnSupplierMismatch;
    public const string BillExceedsReceived = PurchasingProblemCodes.BillExceedsReceived;
    public const string ReturnExceedsBilled = PurchasingProblemCodes.ReturnExceedsBilled;
    public const string AllocationExceedsOutstanding = PurchasingProblemCodes.AllocationExceedsOutstanding;
    public const string AllocationExceedsPayment = PurchasingProblemCodes.AllocationExceedsPayment;
    public const string AllocationSupplierMismatch = PurchasingProblemCodes.AllocationSupplierMismatch;
    public const string RefreshTokenInvalid = AuthProblemCodes.RefreshTokenInvalid;
    public const string RefreshRace = AuthProblemCodes.RefreshRace;
    public const string InvalidResetToken = AuthProblemCodes.InvalidResetToken;
    public const string InvalidCurrentPassword = AuthProblemCodes.InvalidCurrentPassword; // secret-scan:ignore (a problem code name)
    public const string EmailTaken = AuthProblemCodes.EmailTaken;
    public const string MobileTaken = AuthProblemCodes.MobileTaken;
    public const string SessionExpired = AuthProblemCodes.SessionExpired;
    public const string CsrfHeaderMissing = "csrf-header-missing";
    public const string RateLimited = "rate-limited";

    /// <summary>Code for a response that left the pipeline without a body (unmatched route, 401, 415 ...).</summary>
    public static string FromStatus(int status) => status switch
    {
        400 => MalformedRequest,
        401 => Unauthenticated,
        403 => Forbidden,
        404 => NotFound,
        405 => MethodNotAllowed,
        413 => PayloadTooLarge,
        429 => RateLimited,
        415 => UnsupportedMediaType,
        >= 500 => InternalError,
        _ => "error",
    };
}
