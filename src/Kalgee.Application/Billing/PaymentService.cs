using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Companies;
using Kalgee.Application.Notifications;
using Kalgee.Application.Subscriptions;
using Kalgee.Domain.Billing;
using Kalgee.Domain.Companies;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Billing;

/// <summary>Payments of subscription invoices and the payment history (TS-010 steps 6 and 7).</summary>
[AllowCrossTenantQuery("Platform service for the Super Admin (and the payment webhook): the invoices, payments and subscription of one named company.")]
public sealed class PaymentService
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly CompanyService _companies;
    private readonly SubscriptionService _subscriptions;
    private readonly INotificationService _notifications;

    public PaymentService(
        IAppDbContext db, IClock clock, ICurrentUser currentUser, CompanyService companies, SubscriptionService subscriptions,
        INotificationService notifications)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
        _companies = companies;
        _subscriptions = subscriptions;
        _notifications = notifications;
    }

    /// <summary>A payment of the full amount that the Super Admin received outside the platform.</summary>
    public async Task<SubscriptionPaymentDto> RecordManualAsync(Guid invoiceId, ManualPaymentRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = _currentUser.UserId ?? throw new ForbiddenException();
        var invoice = await _db.SubscriptionInvoices.IgnoreQueryFilters().FirstOrDefaultAsync(i => i.Id == invoiceId, cancellationToken)
            ?? throw new NotFoundException();
        var company = await _companies.FindChangeableAsync(invoice.CompanyId, cancellationToken);
        if (invoice.Status != InvoiceStatus.Issued)
        {
            throw NotPayable();
        }

        if (request.Amount != invoice.Total)
        {
            throw new BusinessRuleException(BillingProblemCodes.AmountMismatch, "The amount must be the whole amount of the invoice.");
        }

        if (request.PaidOn > InvoiceService.IndiaDate(_clock.UtcNow))
        {
            throw new ValidationFailedException("paidOn", "The payment date cannot be after today.");
        }

        var payment = new SubscriptionPayment
        {
            CompanyId = invoice.CompanyId,
            InvoiceId = invoice.Id,
            Channel = PaymentChannel.Manual,
            Amount = request.Amount,
            ManualMethod = request.Method,
            Reference = request.Reference.Trim(),
            // A calendar date; midnight UTC reads as the same date in India.
            PaidAt = new DateTimeOffset(request.PaidOn, TimeOnly.MinValue, TimeSpan.Zero),
        };
        _db.SubscriptionPayments.Add(payment);
        await MarkPaidAsync(invoice, payment, company, actor, cancellationToken);
        return SubscriptionPaymentDto.From(payment, invoice.Number);
    }

    /// <summary>
    /// The one "invoice paid" transaction, also for the Razorpay webhook: the payment and the invoice become paid, the
    /// subscription runs to the end of the invoiced period when that is later, the company follows it (a manual suspension stays)
    /// and its Admin is notified, all together. Everything pending in the context is saved with it. A request that loses the race
    /// for the same invoice is refused and stores nothing. The caller must not hold a transaction: this one opens its own.
    /// </summary>
    /// <param name="invoice">Tracked and not yet paid.</param>
    /// <param name="payment">Tracked, new or existing, with its <c>PaidAt</c>.</param>
    /// <param name="company">The tracked company of the invoice.</param>
    /// <param name="actor">The user who recorded it; null for the webhook.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    internal async Task MarkPaidAsync(
        SubscriptionInvoice invoice, SubscriptionPayment payment, Company company, Guid? actor, CancellationToken cancellationToken)
    {
        var paidAt = payment.PaidAt ?? throw new InvalidOperationException("A payment needs its time.");
        payment.Status = PaymentStatus.Paid;
        invoice.MarkPaid(paidAt);
        var emails = await _notifications.NotifyAsync(
            await _notifications.CompanyAdminsAsync(company.Id, cancellationToken),
            NotificationTemplates.PaymentReceived(payment.Id, payment.Amount, invoice.Number),
            cancellationToken);

        // Only the latest subscription moves: an invoice of an earlier one is marked paid and changes nothing else.
        var latest = await _db.Subscriptions.IgnoreQueryFilters()
            .Where(s => s.CompanyId == company.Id)
            .OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id)
            .FirstAsync(cancellationToken);
        var from = latest.Status;
        try
        {
            if (latest.Id == invoice.SubscriptionId && latest.PaidThrough(invoice.PeriodEnd, _subscriptions.TodayFor(company)))
            {
                await _subscriptions.RecordAsync(
                    latest, company, "payment", from, $"Payment received for invoice {invoice.Number}.", actor, cancellationToken);
            }
            else
            {
                await _db.SaveChangesAsync(cancellationToken);
            }
        }
        catch (DbUpdateConcurrencyException)
        {
            // The row version of the invoice stops a second payment; any other conflict stays a version conflict.
            if (await _db.SubscriptionInvoices.IgnoreQueryFilters()
                    .AnyAsync(i => i.Id == invoice.Id && i.Status == InvoiceStatus.Paid, cancellationToken))
            {
                throw NotPayable();
            }

            throw;
        }

        await _notifications.SendEmailsAsync(emails, cancellationToken);
    }

    /// <summary>The payments of a company, newest first (index <c>ix_subscription_payments_company_history</c>).</summary>
    public async Task<PageResult<SubscriptionPaymentDto>> ListAsync(Guid companyId, int? page, int? pageSize, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        // A soft-deleted company can still be read.
        if (!await _db.Companies.AnyAsync(c => c.Id == companyId, cancellationToken))
        {
            throw new NotFoundException();
        }

        var payments = _db.SubscriptionPayments.IgnoreQueryFilters().AsNoTracking().Where(p => p.CompanyId == companyId);
        var total = await payments.LongCountAsync(cancellationToken);
        // An online order that is open or failed has no payment time: it sorts by when it was made.
        var rows = await payments.OrderByDescending(p => p.PaidAt ?? p.CreatedAt).ThenByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id)
            .Skip(request.Skip).Take(request.PageSize)
            .ToListAsync(cancellationToken);
        var invoiceIds = rows.Select(p => p.InvoiceId).Distinct().ToList();
        var numbers = await _db.SubscriptionInvoices.IgnoreQueryFilters()
            .Where(i => i.CompanyId == companyId && invoiceIds.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, i => i.Number, cancellationToken);
        return PageResult<SubscriptionPaymentDto>.From(
            [.. rows.Select(p => SubscriptionPaymentDto.From(p, numbers[p.InvoiceId]))], request, total);
    }

    private static BusinessRuleException NotPayable() =>
        new(BillingProblemCodes.InvoiceNotPayable, "The invoice is already paid.");
}
