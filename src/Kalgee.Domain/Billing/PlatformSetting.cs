using Kalgee.Domain.Common;

namespace Kalgee.Domain.Billing;

/// <summary>One section of the platform's own settings as JSON (TS-010 step 1). Secrets are never stored here.</summary>
public sealed class PlatformSetting : AuditedEntity, IAudited
{
    public const string Billing = "billing";
    public const string Email = "email";
    public const string Sms = "sms";
    public const string Whatsapp = "whatsapp";
    public const string Storage = "storage";
    public const string BankVerification = "bankVerification";
    public const string TaxTemplates = "taxTemplates";
    public const string Retention = "retention";

    /// <summary>Not a section of the contract: the number of saves, which is the <c>version</c> of the whole record.</summary>
    public const string Revision = "revision";

    public string Section { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;
}
