using Kalgee.Domain.Common;
using Kalgee.Domain.Platform;

namespace Kalgee.Domain.Products;

/// <summary>
/// The compliance values of a product by field code (TS-016 step 6), as a JSON object of text. The key is the product's id. The
/// profile is the one of the product's category when the values were saved.
/// </summary>
public sealed class ProductCompliance : AuditedEntity, ITenantOwned
{
    public Guid CompanyId { get; set; }

    public required ComplianceProfileCode ProfileCode { get; set; }

    /// <summary>JSON object, field code to text.</summary>
    public required string Values { get; set; }

    /// <summary>The key of this row is its product's.</summary>
    public void UseProduct(Guid productId) => Id = productId;
}
