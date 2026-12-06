using Kalgee.Domain.Common;

namespace Kalgee.Domain.Masters;

/// <summary>A supplier of one company (TS-013 step 11). Never deleted: an inactive one is hidden from pickers.</summary>
public sealed class Supplier : AuditedEntity, ITenantOwned
{
    public const int MaxNameLength = 200;

    public const int MaxContactPersonLength = 120;

    public const int MaxPhoneLength = 16;

    public const int MaxEmailLength = 254;

    public const int MaxAddressLineLength = 200;

    public const int MaxCityLength = 100;

    public const int MaxPaymentTermsDays = 365;

    public Guid CompanyId { get; set; }

    /// <summary>Unique in the company without regard to case.</summary>
    public required string Name { get; set; }

    public string? ContactPerson { get; set; }

    public string? Phone { get; set; }

    public string? Email { get; set; }

    public string? AddressLine1 { get; set; }

    public string? AddressLine2 { get; set; }

    public string? City { get; set; }

    public string? Pincode { get; set; }

    /// <summary>The GST state code; with a GSTIN, its first two characters.</summary>
    public required string StateCode { get; set; }

    /// <summary>Upper-case and checked; unique in the company. Null for an unregistered supplier.</summary>
    public string? Gstin { get; set; }

    public int PaymentTermsDays { get; set; }

    public bool Active { get; set; } = true;
}
