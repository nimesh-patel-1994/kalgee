using System.Globalization;

using Kalgee.Domain.Common;

namespace Kalgee.Domain.Purchasing;

/// <summary>Part of a payment set against one bill. Append-only: the application role cannot update or delete it (SEC-BE-024).</summary>
public sealed class PaymentAllocation : AuditedLink, ITenantOwned
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();

    public Guid CompanyId { get; set; }

    public Guid SupplierPaymentId { get; init; }

    public Guid PurchaseBillId { get; init; }

    public decimal Amount { get; init; }

    public DateTimeOffset AllocatedAt { get; init; }

    public override string AuditParentType => "supplierPayment";

    public override Guid AuditParentId => SupplierPaymentId;

    public override string AuditField => "allocations";

    public override string AuditValue => string.Create(CultureInfo.InvariantCulture, $"{PurchaseBillId}: {Amount:0.00}");
}
