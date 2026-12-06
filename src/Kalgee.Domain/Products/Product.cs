using Kalgee.Domain.Common;
using Kalgee.Domain.Tax;

namespace Kalgee.Domain.Products;

/// <summary>
/// A finished good of one company (TS-016): identity, prices, tax and category. Exactly one of <see cref="CategoryId"/> and
/// <see cref="GlobalCategoryId"/> is set. Stock, images and compliance values are kept in their own rows.
/// </summary>
public sealed class Product : AuditedEntity, ITenantOwned
{
    public const int MaxNameLength = 200;

    public const int MaxSkuLength = 40;

    public const int MaxBarcodeLength = 48;

    public const int MaxDescriptionLength = 4000;

    public const decimal MaxPrice = 99_999_999.99m;

    public Guid CompanyId { get; set; }

    public required string Name { get; set; }

    /// <summary>Unique in the company without regard to case.</summary>
    public required string Sku { get; set; }

    /// <summary>Unique in the company when set.</summary>
    public string? Barcode { get; set; }

    public Guid? CategoryId { get; set; }

    public Guid? GlobalCategoryId { get; set; }

    public Guid? BrandId { get; set; }

    public Guid UnitId { get; set; }

    public string? Description { get; set; }

    public bool VisibleOnWebsite { get; set; } = true;

    public bool Active { get; set; } = true;

    public decimal? CostPrice { get; set; }

    public decimal Mrp { get; set; }

    public decimal SellingPrice { get; set; }

    public decimal? WholesalePrice { get; set; }

    public required string HsnCode { get; set; }

    public TaxType TaxType { get; set; } = TaxType.Taxable;

    /// <summary>The rates are the company's default and follow it when it changes (TS-014 step 5).</summary>
    public bool TaxOnDefault { get; set; }

    public decimal CgstRate { get; set; }

    public decimal SgstRate { get; set; }

    public decimal IgstRate { get; set; }

    public GstRates Rates => new(CgstRate, SgstRate, IgstRate);

    public void SetRates(GstRates rates)
    {
        ArgumentNullException.ThrowIfNull(rates);
        CgstRate = rates.Cgst;
        SgstRate = rates.Sgst;
        IgstRate = rates.Igst;
    }
}
