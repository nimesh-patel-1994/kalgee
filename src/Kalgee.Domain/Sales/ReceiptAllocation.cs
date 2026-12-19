using System.Globalization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Sales;

/// <summary>Part of a receipt set against one invoice. Append-only: the application role cannot update or delete it (SEC-BE-027).</summary>
public sealed class ReceiptAllocation : AuditedLink, ITenantOwned
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid CompanyId { get; set; }

    public Guid CustomerReceiptId { get; init; }

    public Guid SalesInvoiceId { get; init; }

    public decimal Amount { get; init; }

    public DateTimeOffset AllocatedAt { get; init; }

    public override string AuditParentType => "customerReceipt";

    public override Guid AuditParentId => CustomerReceiptId;

    public override string AuditField => "allocations";

    public override string AuditValue => string.Create(CultureInfo.InvariantCulture, $"{SalesInvoiceId}: {Amount:0.00}");
}
