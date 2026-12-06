using Kalgee.Domain.Common;

namespace Kalgee.Domain.Products;

/// <summary>One image of a product, in order; the first (sort 0) is the main image. The audit trail lists the files on the product.</summary>
public sealed class ProductImage : AuditedLink, ITenantOwned
{
    public const int MaxImages = 8;

    public ProductImage(Guid companyId, Guid productId, Guid fileId, int sortOrder)
    {
        CompanyId = companyId;
        ProductId = productId;
        FileId = fileId;
        SortOrder = sortOrder;
    }

    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid CompanyId { get; set; }

    public Guid ProductId { get; private set; }

    public Guid FileId { get; private set; }

    public int SortOrder { get; set; }

    public override string AuditParentType => "product";

    public override Guid AuditParentId => ProductId;

    public override string AuditField => "imageFileIds";

    public override string AuditValue => FileId.ToString();
}
