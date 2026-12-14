namespace Kalgee.Domain.Purchasing;

/// <summary>Quantities of a goods receipt (TS-026 step 2): never above what is open, and what the order becomes.</summary>
public static class ReceiptRules
{
    public static decimal OpenQuantity(decimal ordered, decimal received) => ordered - received;

    /// <param name="ordered">The quantity of the PO line.</param>
    /// <param name="received">What earlier receipts took.</param>
    /// <param name="requested">The sum of the new receipt's lines naming the PO line.</param>
    public static bool Fits(decimal ordered, decimal received, decimal requested) => requested <= OpenQuantity(ordered, received);

    /// <summary>Closed when every line is fully received, else partly received.</summary>
    public static PurchaseOrderStatus StatusAfter(IEnumerable<(decimal Ordered, decimal Received)> lines) =>
        lines.All(l => OpenQuantity(l.Ordered, l.Received) <= 0) ? PurchaseOrderStatus.Closed : PurchaseOrderStatus.PartlyReceived;
}
