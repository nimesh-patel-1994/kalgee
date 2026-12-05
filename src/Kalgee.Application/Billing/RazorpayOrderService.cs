using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Secrets;
using Kalgee.Domain.Billing;
using Kalgee.Domain.Secrets;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Billing;

/// <summary>
/// The Razorpay order of an own unpaid invoice (TS-022 step 2), read and written inside the signed-in company only. The amount
/// comes from the invoice; nothing here marks anything paid (that is the webhook).
/// </summary>
public sealed class RazorpayOrderService
{
    public const string Currency = "INR";

    /// <summary>The gateway's smallest order: one rupee.</summary>
    private const long MinPaise = 100;

    private readonly IAppDbContext _db;
    private readonly ISecretStore _secrets;
    private readonly IPaymentGateway _gateway;

    public RazorpayOrderService(IAppDbContext db, ISecretStore secrets, IPaymentGateway gateway)
    {
        _db = db;
        _secrets = secrets;
        _gateway = gateway;
    }

    /// <summary>The amount of a payment row or invoice in paise.</summary>
    internal static long Paise(decimal amount) => decimal.ToInt64(decimal.Round(amount * 100, 0, MidpointRounding.AwayFromZero));

    /// <summary>The open order of the invoice for its amount, or a new one.</summary>
    public async Task<RazorpayOrderDto> CreateAsync(Guid invoiceId, CancellationToken cancellationToken)
    {
        // The tenant filter makes another company's invoice "not found".
        var invoice = await _db.SubscriptionInvoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == invoiceId, cancellationToken)
            ?? throw new NotFoundException();
        var amount = Paise(invoice.Total);
        if (invoice.Status != InvoiceStatus.Issued || amount < MinPaise)
        {
            throw new BusinessRuleException(BillingProblemCodes.InvoiceNotPayable, "The invoice cannot be paid online.");
        }

        var keys = await KeysAsync(cancellationToken);

        // One order request per company at a time, so two clicks cannot open two orders.
        // shortcut(BE-065): the lock is held while the gateway answers (bounded by its timeout); upgrade to a unique open-order
        // index when invoice issuing of the same company is seen to wait on it.
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        await _db.LockCompanyBillingAsync(invoice.CompanyId, cancellationToken);
        // shortcut(BE-065): an open order is reused even if the Razorpay account keys were changed after it was made; store the
        // key id with the order when the platform moves between accounts with unpaid orders.
        var orderId = await _db.SubscriptionPayments
            .Where(p => p.InvoiceId == invoice.Id && p.Channel == PaymentChannel.Razorpay && p.Status == PaymentStatus.Created
                && p.Amount == invoice.Total && p.RazorpayOrderId != null)
            .OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id)
            .Select(p => p.RazorpayOrderId)
            .FirstOrDefaultAsync(cancellationToken);
        if (orderId is null)
        {
            orderId = await _gateway.CreateOrderAsync(keys, amount, Currency, invoice.Number, cancellationToken);
            _db.SubscriptionPayments.Add(new SubscriptionPayment
            {
                CompanyId = invoice.CompanyId,
                InvoiceId = invoice.Id,
                Channel = PaymentChannel.Razorpay,
                Status = PaymentStatus.Created,
                Amount = invoice.Total,
                RazorpayOrderId = orderId,
            });
            await _db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new RazorpayOrderDto(orderId, keys.KeyId, amount, Currency, invoice.Number);
    }

    /// <summary>All three secrets are needed: without the webhook secret a payment could never be confirmed.</summary>
    private async Task<PaymentGatewayKeys> KeysAsync(CancellationToken cancellationToken)
    {
        if (_secrets.IsConfigured
            && await ReadAsync(SecretName.RazorpayKeyId, cancellationToken) is { } keyId
            && await ReadAsync(SecretName.RazorpayKeySecret, cancellationToken) is { } keySecret
            && (await _secrets.ListAsync(SecretValue.PlatformScope, cancellationToken)).ContainsKey(SecretNames.Of(SecretName.RazorpayWebhookSecret)))
        {
            return new PaymentGatewayKeys(keyId, keySecret);
        }

        throw new BusinessRuleException(BillingProblemCodes.OnlinePaymentNotConfigured, "Online payment is not set up yet.");
    }

    private Task<string?> ReadAsync(SecretName name, CancellationToken cancellationToken) =>
        _secrets.ReadAsync(SecretValue.PlatformScope, SecretNames.Of(name), cancellationToken);
}
