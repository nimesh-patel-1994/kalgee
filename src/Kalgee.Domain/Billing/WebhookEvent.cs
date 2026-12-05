using Kalgee.Domain.Common;

namespace Kalgee.Domain.Billing;

/// <summary>What an accepted webhook event led to.</summary>
public enum WebhookOutcome
{
    Paid,
    Failed,
    Excess,
    Ignored,
}

/// <summary>
/// One signed webhook event, recorded once by provider and event id in the same save as its effect, so a repeated delivery does
/// nothing (TS-022 step 4). Only ever added; the body is not kept.
/// </summary>
public sealed class WebhookEvent : Entity
{
    public const string Razorpay = "razorpay";

    public required string Provider { get; init; }

    public required string EventId { get; init; }

    public required string EventType { get; init; }

    public WebhookOutcome Outcome { get; set; } = WebhookOutcome.Ignored;

    public required DateTimeOffset ReceivedAt { get; init; }
}
