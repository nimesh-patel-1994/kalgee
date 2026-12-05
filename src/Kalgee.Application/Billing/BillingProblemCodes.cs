namespace Kalgee.Application.Billing;

/// <summary>Problem codes of billing (TS-010).</summary>
public static class BillingProblemCodes
{
    public const string BillingSettingsMissing = "billing-settings-missing";
    public const string SecretStoreNotConfigured = "secret-store-not-configured"; // secret-scan:ignore (a problem code name)
    public const string NoSubscription = "no-subscription";
    public const string InvoiceExists = "invoice-exists";
    public const string InvoiceNotPayable = "invoice-not-payable";
    public const string AmountMismatch = "amount-mismatch";
    public const string OnlinePaymentNotConfigured = "online-payment-not-configured";
    public const string InvalidSignature = "invalid-signature";
}
