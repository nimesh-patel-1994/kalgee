using System.Globalization;

using Kalgee.Domain.Notifications;

namespace Kalgee.Application.Notifications;

/// <summary>What one notification says. Built by <see cref="NotificationTemplates"/> only (SEC-BE-016).</summary>
public sealed record NotificationContent(NotificationType Type, string Title, string Body, string DedupeKey);

/// <summary>The fixed texts of every notification type, in plain text.</summary>
public static class NotificationTemplates
{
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

    private static string Date(DateOnly date) => date.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
}
