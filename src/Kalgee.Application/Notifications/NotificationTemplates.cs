using System.Globalization;

using Kalgee.Domain.Notifications;
using Kalgee.Domain.Stock;

namespace Kalgee.Application.Notifications;

/// <summary>What one notification says. Built by <see cref="NotificationTemplates"/> only (SEC-BE-016).</summary>
public sealed record NotificationContent(NotificationType Type, string Title, string Body, string DedupeKey)
{
    /// <summary>An app-relative path, stored on the notification.</summary>
    public string? Link { get; init; }
}

/// <summary>The stock adjustment an approval notification is about (SEC-BE-020: no holding costs).</summary>
public sealed record AdjustmentSummary(AdjustmentDirection Direction, decimal Quantity, string UnitCode, string ItemName, decimal Value);

/// <summary>The fixed texts of every notification type, in plain text.</summary>
public static class NotificationTemplates
{
    /// <summary>The length of <c>notifications.body</c>; titles here are fixed and short.</summary>
    private const int MaxBodyLength = 1000;

    public static NotificationContent SubscriptionExpiring(Guid subscriptionId, string planName, DateOnly endDate, int days) => new(
        NotificationType.SubscriptionExpiring,
        days == 1 ? "Your subscription ends in 1 day" : string.Create(CultureInfo.InvariantCulture, $"Your subscription ends in {days} days"),
        $"The {planName} plan ends on {Date(endDate)}. Renew it to keep using Kalagee without interruption.",
        string.Create(CultureInfo.InvariantCulture, $"sub:{subscriptionId}:{endDate:yyyy-MM-dd}:{days}"));

    public static NotificationContent SubscriptionExpired(Guid subscriptionId, string planName, DateOnly endDate) => new(
        NotificationType.SubscriptionExpired,
        "Your subscription has expired",
        $"The {planName} plan ended on {Date(endDate)} and the company is suspended. Renew it to use Kalagee again.",
        string.Create(CultureInfo.InvariantCulture, $"sub:{subscriptionId}:{endDate:yyyy-MM-dd}:expired"));

    /// <summary>For a recorded payment of a subscription invoice (BE-028).</summary>
    public static NotificationContent PaymentReceived(Guid paymentId, decimal amount, string invoiceNumber) => new(
        NotificationType.PaymentReceived,
        "Payment received",
        string.Create(CultureInfo.InvariantCulture, $"We received INR {amount:0.00} for invoice {invoiceNumber}."),
        $"payment:{paymentId}");

    /// <summary>To the Company Admins when a staff adjustment waits for approval (TS-017 MS-1.4 step 6a).</summary>
    public static NotificationContent ApprovalRequested(Guid requestId, string requesterName, AdjustmentSummary adjustment)
    {
        ArgumentNullException.ThrowIfNull(adjustment);
        return new(
            NotificationType.ApprovalRequested,
            "Stock adjustment waiting for approval",
            Cut($"{Cut(requesterName, 100)} asks to {Describe(adjustment)}.", MaxBodyLength),
            $"approval:{requestId}:requested")
        {
            Link = "/approvals",
        };
    }

    /// <summary>
    /// To the requester when the request is decided: <paramref name="outcome"/> is the adjustment's new status (applied, rejected or
    /// failed), <paramref name="detail"/> the rejection note or the failure reason.
    /// </summary>
    public static NotificationContent ApprovalDecided(Guid requestId, AdjustmentStatus outcome, AdjustmentSummary adjustment, string? detail)
    {
        ArgumentNullException.ThrowIfNull(adjustment);
        var (status, word, label) = outcome switch
        {
            AdjustmentStatus.Applied => ("applied", "approved", null),
            AdjustmentStatus.Rejected => ("rejected", "rejected", "Note"),
            AdjustmentStatus.Failed => ("failed", "failed", "Reason"),
            _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Only a decided adjustment is notified."),
        };
        var body = $"Your request to {Describe(adjustment)} was {(outcome == AdjustmentStatus.Failed ? "approved but could not be posted" : word)}.";
        if (label is not null && !string.IsNullOrWhiteSpace(detail))
        {
            body += $" {label}: {Cut(detail, 500)}";
        }

        return new(NotificationType.ApprovalDecided, $"Stock adjustment {word}", Cut(body, MaxBodyLength), $"approval:{requestId}:decided")
        {
            Link = "/stock/adjustments?status=" + status,
        };
    }

    /// <summary>To the Company Admins when the daily job raised new alerts, once per company date (TS-019 step 2c).</summary>
    public static NotificationContent StockAlerts(DateOnly date, int lowStock, int expiry) => new(
        NotificationType.StockAlerts,
        "New stock alerts",
        string.Create(CultureInfo.InvariantCulture, $"New alerts: {lowStock} low stock, {expiry} expiry."),
        string.Create(CultureInfo.InvariantCulture, $"stock-alerts:{date:yyyy-MM-dd}"))
    {
        Link = "/alerts",
    };

    public static NotificationContent PurchaseOrderApprovalRequested(
        Guid requestId, Guid purchaseOrderId, string requesterName, string number, string supplierName, decimal amount) => new(
        NotificationType.ApprovalRequested,
        "Purchase order waiting for approval",
        Cut(string.Create(CultureInfo.InvariantCulture, $"{Cut(requesterName, 100)} asks to approve {number} to {Cut(supplierName, 200)} (value ₹{amount:#,##0.00})."), MaxBodyLength),
        $"approval:{requestId}:requested")
        {
            Link = $"/purchasing/orders/{purchaseOrderId}",
        };

    public static NotificationContent PurchaseOrderDecided(
        Guid requestId, Guid purchaseOrderId, bool approved, string number, string supplierName, decimal amount, string? note)
    {
        var word = approved ? "approved" : "rejected";
        var body = string.Create(CultureInfo.InvariantCulture, $"Your purchase order {number} to {Cut(supplierName, 200)} (value ₹{amount:#,##0.00}) was {word}.");
        if (!approved && !string.IsNullOrWhiteSpace(note))
        {
            body += $" Note: {Cut(note, 500)}";
        }

        return new(NotificationType.ApprovalDecided, $"Purchase order {word}", Cut(body, MaxBodyLength), $"approval:{requestId}:decided")
        {
            Link = $"/purchasing/orders/{purchaseOrderId}",
        };
    }

    private static string Describe(AdjustmentSummary a) => string.Create(
        CultureInfo.InvariantCulture,
        $"{(a.Direction == AdjustmentDirection.Add ? "add" : "reduce")} {a.Quantity:0.###} {a.UnitCode} of {Cut(a.ItemName, 200)} (value ₹{a.Value:#,##0.00})");

    /// <summary>Plain text cut to fit a column, marked with an ellipsis.</summary>
    private static string Cut(string text, int max) => text.Length <= max ? text : string.Concat(text.AsSpan(0, max - 1), "…");

    private static string Date(DateOnly date) => date.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
}
