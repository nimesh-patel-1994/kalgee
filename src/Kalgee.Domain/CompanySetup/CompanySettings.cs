using Kalgee.Domain.Common;

namespace Kalgee.Domain.CompanySetup;

public enum InvoiceTemplate
{
    /// <summary>A4.</summary>
    Standard,

    /// <summary>80 mm receipt.</summary>
    Thermal,
}

public enum RmcPriceBasis
{
    Latest,
    Average,
    BatchActual,
}

/// <summary>
/// The settings of one company (TS-012 step 3); the row is made by the first save, so a new instance holds the defaults (OQ-36).
/// The bank account number is not here: it is a secret of the company.
/// </summary>
public sealed class CompanySettings : AuditedEntity, ITenantOwned
{
    public const int MaxBankNameLength = 100;

    public const int MaxHolderLength = 120;

    public const int MaxPrefixLength = 5;

    public const int MaxAlertSteps = 3;

    public const int MaxAlertDays = 365;

    public const decimal MaxApprovalValue = 99_999_999m;

    public const int MinIdleTimeoutMinutes = 5;

    public const int MaxIdleTimeoutMinutes = 240;

    public const int MaxTermsLength = 1000;

    public const int MaxUpiIdLength = 320;

    /// <summary>A UPI virtual payment address.</summary>
    public const string UpiIdPattern = @"^[a-zA-Z0-9.\-_]{2,256}@[a-zA-Z]{2,64}\z";

    public Guid CompanyId { get; set; }

    /// <summary>Plain text printed on sales invoices; line breaks are kept.</summary>
    public string? InvoiceTerms { get; set; }

    /// <summary>For the payment QR; printed on every invoice, so stored plain.</summary>
    public string? UpiId { get; set; }

    public bool PrintBankOnInvoice { get; set; } = true;

    public string? FssaiLicenceNumber { get; set; }

    public string? BankName { get; set; }

    public string? BankBranch { get; set; }

    public string? BankIfsc { get; set; }

    public string? BankAccountHolder { get; set; }

    public InvoiceTemplate InvoiceTemplate { get; set; } = InvoiceTemplate.Standard;

    public string InvoicePrefix { get; set; } = "INV";

    /// <summary>Days before expiry at which an alert is raised, largest first.</summary>
#pragma warning disable CA1819 // smallint[] column
    public short[] ExpiryAlertDays { get; set; } = [30, 15, 7];
#pragma warning restore CA1819

    /// <summary>Stock adjustments above this value need approval (TS-017).</summary>
    public decimal ApprovalValue { get; set; } = 5000m;

    /// <summary>Purchase orders above this value need approval (TS-025, OQ-57); null means <see cref="ApprovalValue"/>.</summary>
    public decimal? PoApprovalValue { get; set; }

    /// <summary>Null means the platform's timeout.</summary>
    public int? IdleTimeoutMinutes { get; set; }

    public RmcPriceBasis RmcPriceBasis { get; set; } = RmcPriceBasis.Average;
}
