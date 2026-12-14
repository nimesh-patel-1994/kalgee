using Kalgee.Domain.Common;

namespace Kalgee.Domain.Purchasing;

/// <summary>One delivery photo of a goods receipt, in the order added.</summary>
public sealed class GoodsReceiptPhoto : AuditedLink, ITenantOwned
{
    public Guid CompanyId { get; set; }

    public Guid GoodsReceiptId { get; init; }

    public Guid FileId { get; init; }

    public short SortOrder { get; init; }

    public override string AuditParentType => "goodsReceipt";

    public override Guid AuditParentId => GoodsReceiptId;

    public override string AuditField => "photos";

    public override string AuditValue => FileId.ToString();
}
