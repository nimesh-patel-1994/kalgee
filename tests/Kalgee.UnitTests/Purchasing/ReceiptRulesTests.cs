using Kalgee.Domain.Purchasing;

namespace Kalgee.UnitTests.Purchasing;

/// <summary>Open quantity and the status after a receipt (TS-026 step 2).</summary>
[Trait("Scenario", "BE-T-173")]
[Trait("Batch", "WB-2.1.2")]
public sealed class ReceiptRulesTests
{
    [Fact]
    public void Receipts_FitTheOpenQuantity_AndCloseTheOrderWhenAllIsReceived()
    {
        Assert.True(ReceiptRules.Fits(100, 0, 60));
        Assert.Equal(40, ReceiptRules.OpenQuantity(100, 60));
        Assert.Equal(PurchaseOrderStatus.PartlyReceived, ReceiptRules.StatusAfter([(100m, 60m)]));
        Assert.True(ReceiptRules.Fits(100, 60, 40));
        Assert.Equal(PurchaseOrderStatus.Closed, ReceiptRules.StatusAfter([(100m, 100m)]));
        Assert.False(ReceiptRules.Fits(100, 100, 1));
        // Two lines of one receipt naming one PO line are summed by the caller: 30 + 11 against 40 open.
        Assert.False(ReceiptRules.Fits(100, 60, 30 + 11));
    }

    [Fact]
    public void OneOpenLine_KeepsTheOrderPartlyReceived()
    {
        Assert.Equal(PurchaseOrderStatus.PartlyReceived, ReceiptRules.StatusAfter([(1m, 1m), (2m, 1.999m)]));
        Assert.False(PurchaseOrderRules.Allows(PurchaseOrderAction.Receive, PurchaseOrderStatus.Closed, PurchaseOrderApproval.None, true));
    }
}
