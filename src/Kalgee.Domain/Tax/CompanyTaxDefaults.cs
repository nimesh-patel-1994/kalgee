using Kalgee.Domain.Common;

namespace Kalgee.Domain.Tax;

/// <summary>The default tax of one company (TS-014 step 3); the row is made by the first save.</summary>
public sealed class CompanyTaxDefaults : AuditedEntity, ITenantOwned
{
    public Guid CompanyId { get; set; }

    public Guid TaxSystemId { get; set; }

    public decimal CgstRate { get; set; }

    public decimal SgstRate { get; set; }

    public decimal IgstRate { get; set; }

    public bool PricesIncludeTax { get; set; }

    /// <summary>CGST equals SGST, and IGST is their sum.</summary>
    public static bool IsValidSplit(decimal cgst, decimal sgst, decimal igst) => cgst == sgst && igst == cgst + sgst;
}
