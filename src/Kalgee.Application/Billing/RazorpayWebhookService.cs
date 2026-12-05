using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Kalgee.Application.Audit;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Secrets;
using Kalgee.Domain.Billing;
using Kalgee.Domain.Secrets;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Kalgee.Application.Billing;

/// <summary>
/// Razorpay events (TS-022 step 4, SEC-BE-011). The signature over the raw bytes is checked first; an event is recorded in the
/// same save as its effect, so it counts once. There is no transaction around the whole event: the "invoice paid" transaction of
/// <see cref="PaymentService"/> saves everything pending, and a lost race is run again from the stored state. The body is never
/// logged.
/// </summary>
[AllowCrossTenantQuery("The signed payment webhook has no tenant: it reads and writes the payment, invoice and company that the order id names.")]
public sealed partial class RazorpayWebhookService
{
    /// <summary>The largest body accepted.</summary>
    public const int MaxBodyBytes = 64 * 1024;

    public const string RejectedEvent = "webhook-rejected";

    private const string Captured = "payment.captured";
    private const string OrderPaid = "order.paid";
    private const string Failed = "payment.failed";
    private const int MaxSignatureLength = 200;
    private const int MaxIdLength = 100;
    private const int Attempts = 3;

    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ISecretStore _secrets;
    private readonly PaymentService _payments;
    private readonly IAuditWriter _audit;
    private readonly ILogger<RazorpayWebhookService> _logger;

    public RazorpayWebhookService(
        IAppDbContext db, IClock clock, ISecretStore secrets, PaymentService payments, IAuditWriter audit,
        ILogger<RazorpayWebhookService> logger)
    {
        _db = db;
        _clock = clock;
        _secrets = secrets;
        _payments = payments;
        _audit = audit;
        _logger = logger;
    }

    /// <summary>
    /// Returns when the event was processed, had been processed or is of no interest. A failure throws, so the gateway sends the
    /// event again.
    /// </summary>
    /// <param name="body">The raw bytes the signature covers.</param>
    /// <param name="signature">Header <c>X-Razorpay-Signature</c>.</param>
    /// <param name="eventId">Header <c>X-Razorpay-Event-Id</c>.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    public async Task ProcessAsync(ReadOnlyMemory<byte> body, string? signature, string? eventId, CancellationToken cancellationToken)
    {
        RequireHeader("X-Razorpay-Signature", signature, MaxSignatureLength);
        RequireHeader("X-Razorpay-Event-Id", eventId, MaxIdLength);
        if (!await IsSignedAsync(body, signature!, cancellationToken))
        {
            LogRejected("invalid-signature");
            await _audit.WriteAsync(
                new SecurityEvent(RejectedEvent, null, null) { EntityType = "razorpayWebhook", Reason = "invalid-signature" },
                cancellationToken);
            throw new InvalidRequestException(BillingProblemCodes.InvalidSignature, "The signature is not valid.");
        }

        var notice = Parse(body);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await ApplyAsync(notice, eventId!, cancellationToken);
                return;
            }
            catch (Exception ex) when (IsLostRace(ex))
            {
                if (attempt == Attempts)
                {
                    // A server failure, not an answer about the request: the gateway tries again later.
                    throw new InvalidOperationException("The webhook event could not be stored.", ex);
                }

                // The other write has committed: the next run reads its result.
                _db.ChangeTracker.Clear();
            }
        }
    }

    private static bool IsLostRace(Exception ex) =>
        ex is DbUpdateConcurrencyException or BusinessRuleException { Code: BillingProblemCodes.InvoiceNotPayable }
        || UniqueViolationRetry.IsUniqueViolation(ex);

    private void RequireHeader(string name, string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maxLength)
        {
            LogRejected("missing-header");
            throw new ValidationFailedException(name, $"{name} is required, at most {maxLength} characters.");
        }
    }

    /// <summary>HMAC-SHA256 of the raw bytes in hexadecimal, compared in constant time. Without a stored secret nothing is signed.</summary>
    private async Task<bool> IsSignedAsync(ReadOnlyMemory<byte> body, string signature, CancellationToken cancellationToken)
    {
        var secret = _secrets.IsConfigured
            ? await _secrets.ReadAsync(SecretValue.PlatformScope, SecretNames.Of(SecretName.RazorpayWebhookSecret), cancellationToken)
            : null;
        if (secret is null)
        {
            LogNotConfigured();
            return false;
        }

        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body.Span);
        var given = new byte[expected.Length];
        return signature.Length == expected.Length * 2
            && Convert.FromHexString(signature, given, out _, out _) == System.Buffers.OperationStatus.Done
            && CryptographicOperations.FixedTimeEquals(expected, given);
    }

    private Notice Parse(ReadOnlyMemory<byte> body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (Text(root, "event") is { Length: > 0 and <= MaxIdLength } type)
            {
                var payment = Child(Child(Child(root, "payload"), "payment"), "entity");
                long? amount = Child(payment, "amount") is { ValueKind: JsonValueKind.Number } number && number.TryGetInt64(out var paise)
                    ? paise
                    : null;
                return new Notice(type, Id(payment, "order_id"), Id(payment, "id"), amount, Text(payment, "currency"));
            }
        }
        catch (JsonException)
        {
            // Answered below; the message could quote the body.
        }

        LogRejected("unreadable-body");
        throw new ValidationFailedException("body", "The event could not be read.");

        static JsonElement Child(JsonElement element, string name) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;

        static string? Text(JsonElement element, string name) =>
            Child(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

        static string? Id(JsonElement element, string name) =>
            Text(element, name) is { Length: > 0 and <= MaxIdLength } id ? id : null;
    }

    private async Task ApplyAsync(Notice notice, string eventId, CancellationToken cancellationToken)
    {
        if (await _db.WebhookEvents.AnyAsync(e => e.Provider == WebhookEvent.Razorpay && e.EventId == eventId, cancellationToken))
        {
            LogRepeated(eventId);
            return;
        }

        var record = new WebhookEvent
        {
            Provider = WebhookEvent.Razorpay,
            EventId = eventId,
            EventType = notice.Type,
            ReceivedAt = _clock.UtcNow,
        };
        _db.WebhookEvents.Add(record);

        if (notice.Type is not (Captured or OrderPaid or Failed))
        {
            LogIgnored(eventId, "unknown-event");
        }
        else if (notice.OrderId is null
            || await _db.SubscriptionPayments.IgnoreQueryFilters()
                .FirstOrDefaultAsync(p => p.RazorpayOrderId == notice.OrderId, cancellationToken) is not { } order)
        {
            LogIgnored(eventId, "unknown-order");
        }
        else if (notice.Type == Failed)
        {
            // A late failure never undoes a payment.
            if (order.Status == PaymentStatus.Created)
            {
                order.Status = PaymentStatus.Failed;
                record.Outcome = WebhookOutcome.Failed;
            }
        }
        else
        {
            await CaptureAsync(record, order, notice, cancellationToken);
        }

        // Nothing is left to save after a payment, which saved the event with it.
        await _db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Money arrived for the order: it pays the invoice, or is kept as <c>excess</c> to be refunded by hand.</summary>
    private async Task CaptureAsync(WebhookEvent record, SubscriptionPayment order, Notice notice, CancellationToken cancellationToken)
    {
        if (notice.PaymentId is not { } paymentId
            || notice.AmountPaise != RazorpayOrderService.Paise(order.Amount)
            || notice.Currency != RazorpayOrderService.Currency)
        {
            LogMismatch(record.EventId, order.Id);
            return;
        }

        // payment.captured and order.paid tell of the same payment.
        if (await _db.SubscriptionPayments.IgnoreQueryFilters().AnyAsync(p => p.RazorpayPaymentId == paymentId, cancellationToken))
        {
            return;
        }

        var invoice = await _db.SubscriptionInvoices.IgnoreQueryFilters().FirstAsync(i => i.Id == order.InvoiceId, cancellationToken);
        var company = await _db.Companies.FirstAsync(c => c.Id == order.CompanyId, cancellationToken);
        var target = order;
        if (order.Status is PaymentStatus.Paid or PaymentStatus.Excess)
        {
            // A second capture on one order: the order id stays on the first row (it is unique).
            target = new SubscriptionPayment
            {
                CompanyId = order.CompanyId,
                InvoiceId = order.InvoiceId,
                Channel = PaymentChannel.Razorpay,
                Amount = order.Amount,
            };
            _db.SubscriptionPayments.Add(target);
        }

        target.RazorpayPaymentId = paymentId;
        target.Reference = paymentId;
        target.PaidAt = record.ReceivedAt;
        if (target == order && invoice.Status == InvoiceStatus.Issued && company.DeletedAt is null)
        {
            record.Outcome = WebhookOutcome.Paid;
            await _payments.MarkPaidAsync(invoice, target, company, null, cancellationToken);
        }
        else
        {
            target.Status = PaymentStatus.Excess;
            record.Outcome = WebhookOutcome.Excess;
            LogExcess(record.EventId, target.Id, invoice.Id);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Razorpay webhook rejected: {Reason}")]
    private partial void LogRejected(string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Razorpay webhook secret is not set up, so no event can be verified")]
    private partial void LogNotConfigured();

    [LoggerMessage(Level = LogLevel.Information, Message = "Razorpay event {EventId} was already processed")]
    private partial void LogRepeated(string eventId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Razorpay event {EventId} ignored: {Reason}")]
    private partial void LogIgnored(string eventId, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Razorpay event {EventId} ignored: payment id, amount or currency do not match payment {PaymentRowId}")]
    private partial void LogMismatch(string eventId, Guid paymentRowId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Razorpay event {EventId}: payment {PaymentRowId} for invoice {InvoiceId} is excess and needs a manual refund")]
    private partial void LogExcess(string eventId, Guid paymentRowId, Guid invoiceId);

    /// <summary>The few fields of an event that are used.</summary>
    private sealed record Notice(string Type, string? OrderId, string? PaymentId, long? AmountPaise, string? Currency);
}
