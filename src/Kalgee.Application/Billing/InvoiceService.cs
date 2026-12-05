using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Application.Companies;
using Kalgee.Domain.Billing;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Subscriptions;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Billing;

/// <summary>Issuing and reading subscription invoices (TS-010 steps 2 to 5).</summary>
[AllowCrossTenantQuery("Platform service for the Super Admin, the renewal and the renewal invoice job: the invoices and subscriptions of any company. The company's own reads use the filtered set.")]
public sealed class InvoiceService
{
    private readonly IAppDbContext _db;
    private readonly IClock _clock;
    private readonly PlatformSettingsService _settings;
    private readonly IInvoicePdfRenderer _pdf;

    public InvoiceService(IAppDbContext db, IClock clock, PlatformSettingsService settings, IInvoicePdfRenderer pdf)
    {
        _db = db;
        _clock = clock;
        _settings = settings;
        _pdf = pdf;
    }

    /// <summary>Invoices of all companies, newest first.</summary>
    public async Task<PageResult<SubscriptionInvoiceDto>> ListAsync(InvoiceListQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var invoices = _db.SubscriptionInvoices.IgnoreQueryFilters();
        if (query.CompanyId is { } companyId)
        {
            invoices = invoices.Where(i => i.CompanyId == companyId);
        }

        if (query.Status is { } status)
        {
            var wanted = status switch
            {
                "issued" => InvoiceStatus.Issued,
                "paid" => InvoiceStatus.Paid,
                _ => throw new ValidationFailedException("status", "status must be issued or paid."),
            };
            invoices = invoices.Where(i => i.Status == wanted);
        }

        if (SearchTerm.Parse(query.Q) is { } term)
        {
            // SQL lower(), compared with the lower-case term.
#pragma warning disable CA1304, CA1311, CA1862
            invoices = invoices.Where(i => i.Number.ToLower().Contains(term)
                || _db.Companies.Any(c => c.Id == i.CompanyId && c.Name.ToLower().Contains(term)));
#pragma warning restore CA1304, CA1311, CA1862
        }

        return await PageAsync(invoices, page, cancellationToken);
    }

    /// <summary>The invoices of the signed-in company, newest first.</summary>
    public Task<PageResult<SubscriptionInvoiceDto>> ListOwnAsync(int? page, int? pageSize, CancellationToken cancellationToken) =>
        PageAsync(_db.SubscriptionInvoices, PageRequest.Create(page, pageSize), cancellationToken);

    public async Task<SubscriptionInvoiceDto> GetAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        SubscriptionInvoiceDto.From(await FindAsync(_db.SubscriptionInvoices.IgnoreQueryFilters(), invoiceId, cancellationToken));

    public async Task<InvoiceFile> GetPdfAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        ToFile(await FindAsync(_db.SubscriptionInvoices.IgnoreQueryFilters(), invoiceId, cancellationToken));

    /// <summary>An invoice of another company is "not found".</summary>
    public async Task<InvoiceFile> GetOwnPdfAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        ToFile(await FindAsync(_db.SubscriptionInvoices, invoiceId, cancellationToken));

    /// <summary>The invoice of one period of the company's latest subscription, asked for by the Super Admin.</summary>
    public async Task<SubscriptionInvoiceDto> IssueAsync(IssueInvoiceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var company = await _db.Companies.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.CompanyId && c.DeletedAt == null, cancellationToken)
            ?? throw new NotFoundException();
        await _db.EnsureNotOffboardingAsync(company.Id, cancellationToken);
        var billing = await _settings.FindBillingAsync(cancellationToken)
            ?? throw new BusinessRuleException(BillingProblemCodes.BillingSettingsMissing, "Complete the billing settings before issuing invoices.");
        var subscription = await _db.Subscriptions.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.CompanyId == company.Id)
            .OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.Id)
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new BusinessRuleException(BillingProblemCodes.NoSubscription, "The company has no subscription.");
        // A payment moves the subscription to the end of the invoiced period, so a period far from it is refused.
        if (request.PeriodStart < subscription.StartDate || request.PeriodStart > subscription.EndDate.AddDays(1))
        {
            throw new ValidationFailedException("periodStart", "Choose a day from the start of the subscription to the day after its end.");
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var invoice = await AddAsync(billing, subscription, company, request.PeriodStart, cancellationToken)
            ?? throw new ConflictException(BillingProblemCodes.InvoiceExists, "An invoice of the subscription already covers some or all of this period.");
        await transaction.CommitAsync(cancellationToken);
        return SubscriptionInvoiceDto.From(invoice);
    }

    /// <summary>
    /// The invoice of a renewal period, inside the caller's transaction. Nothing happens while the billing settings are missing or
    /// when an invoice already covers some or all of the period.
    /// </summary>
    /// <returns>True when an invoice was issued.</returns>
    internal async Task<bool> IssueRenewalAsync(Subscription subscription, Company company, DateOnly periodStart, CancellationToken cancellationToken) =>
        await _settings.FindBillingAsync(cancellationToken) is { } billing
        && await AddAsync(billing, subscription, company, periodStart, cancellationToken) is not null;

    /// <summary>The platform's own calendar date: invoice dates, payment dates and the financial year are Indian dates.</summary>
    internal static DateOnly IndiaDate(DateTimeOffset now) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(CompanyProfile.DefaultTimezone)).DateTime);

    /// <summary>Indexes <c>ix_subscription_invoices_company_issued</c> and <c>ix_subscription_invoices_status_issued</c>.</summary>
    private static async Task<PageResult<SubscriptionInvoiceDto>> PageAsync(
        IQueryable<SubscriptionInvoice> invoices, PageRequest page, CancellationToken cancellationToken)
    {
        var total = await invoices.LongCountAsync(cancellationToken);
        var rows = await invoices.AsNoTracking()
            .OrderByDescending(i => i.IssueDate).ThenByDescending(i => i.CreatedAt).ThenByDescending(i => i.Id)
            .Skip(page.Skip).Take(page.PageSize)
            .ToListAsync(cancellationToken);
        return PageResult<SubscriptionInvoiceDto>.From([.. rows.Select(SubscriptionInvoiceDto.From)], page, total);
    }

    private static async Task<SubscriptionInvoice> FindAsync(IQueryable<SubscriptionInvoice> invoices, Guid invoiceId, CancellationToken cancellationToken) =>
        await invoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == invoiceId, cancellationToken) ?? throw new NotFoundException();

    private InvoiceFile ToFile(SubscriptionInvoice invoice) =>
        new(_pdf.Render(invoice), invoice.Number.Replace('/', '-') + ".pdf");

    /// <summary>
    /// Numbers, adds and saves the invoice inside the current transaction, so a number is used only when its invoice is stored; null
    /// when an invoice of the subscription overlaps the period.
    /// </summary>
    private async Task<SubscriptionInvoice?> AddAsync(
        BillingSettingsDto billing, Subscription subscription, Company company, DateOnly periodStart, CancellationToken cancellationToken)
    {
        // One issuer per company at a time, so the check below cannot be passed twice.
        await _db.LockCompanyBillingAsync(company.Id, cancellationToken);
        var periodEnd = BillingPeriod.End(periodStart, subscription.Cycle);
        if (await _db.SubscriptionInvoices.IgnoreQueryFilters()
                .AnyAsync(i => i.SubscriptionId == subscription.Id && i.PeriodStart <= periodEnd && i.PeriodEnd >= periodStart, cancellationToken))
        {
            return null;
        }

        var now = _clock.UtcNow;
        var issueDate = IndiaDate(now);
        var financialYear = InvoiceNumber.FinancialYear(issueDate);
        var sequence = await _db.NextDocumentNumberAsync(DocumentSequence.SubscriptionInvoices, financialYear, now, cancellationToken);
        string?[] address = [company.AddressLine1, company.AddressLine2, company.City, company.Pincode];
        var invoice = SubscriptionInvoice.Issue(
            company.Id,
            subscription.Id,
            InvoiceNumber.Format(billing.InvoicePrefix, financialYear, sequence),
            issueDate,
            periodStart,
            periodEnd,
            new InvoiceParty(billing.LegalName, billing.Gstin, billing.Address),
            new InvoiceParty(company.Name, company.Gstin, string.Join(", ", address.Where(part => !string.IsNullOrWhiteSpace(part)))),
            billing.Sac,
            billing.TaxRate,
            subscription.Price);
        _db.SubscriptionInvoices.Add(invoice);
        await _db.SaveChangesAsync(cancellationToken);
        return invoice;
    }
}
