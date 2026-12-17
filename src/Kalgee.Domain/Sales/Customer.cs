using Kalgee.Domain.Common;

namespace Kalgee.Domain.Sales;

/// <summary>A buyer of the company (minimal record, OQ-79); invoices keep their own copy of these details.</summary>
public sealed class Customer : AuditedEntity, ITenantOwned
{
    public const int MinNameLength = 2;

    public const int MaxNameLength = 120;

    public const int MaxEmailLength = 254;

    public const int MaxAddressLineLength = 120;

    public const int MaxCityLength = 60;

    public const int MaxPaymentTermsDays = 365;

    public Guid CompanyId { get; set; }

    public required string Name { get; set; }

    public string? Mobile { get; set; }

    public string? Email { get; set; }

    public string? Gstin { get; set; }

    /// <summary>The billing state.</summary>
    public required string StateCode { get; set; }

    public string? BillingLine1 { get; set; }

    public string? BillingLine2 { get; set; }

    public string? BillingCity { get; set; }

    public string? BillingPincode { get; set; }

    public string? ShippingLine1 { get; set; }

    public string? ShippingLine2 { get; set; }

    public string? ShippingCity { get; set; }

    public string? ShippingPincode { get; set; }

    public string? ShippingStateCode { get; set; }

    public CustomerType CustomerType { get; set; }

    public int PaymentTermsDays { get; set; }

    public bool Active { get; set; } = true;
}
