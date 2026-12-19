using System.Diagnostics;

using FluentValidation;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Stock;
using Kalgee.Domain.Sales;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Sales;

/// <summary>
/// The offline invoice upload of a phone (REQ-146, TS-032 step 8, SEC-BE-029): the queued invoices run one by one, each in its own
/// transaction through <see cref="SalesInvoiceService"/>, so FEFO, expiry, MRP and stock are checked again under the locks and the
/// numbers come from the server. The device time is kept as data; the invoice date is the device's day (bounded by
/// <see cref="DeviceTimeRule"/>), never later than the server's today. A refusal of one item never touches another.
/// </summary>
public sealed class SalesSyncService
{
    private const string ProblemTypePrefix = "urn:kalgee:problem:";

    private readonly IAppDbContext _db;
    private readonly SalesInvoiceService _invoices;
    private readonly IValidator<SalesInvoiceRequest> _validator;
    private readonly RequestContext _request;
    private readonly IClock _clock;

    public SalesSyncService(
        IAppDbContext db, SalesInvoiceService invoices, IValidator<SalesInvoiceRequest> validator, RequestContext request, IClock clock)
    {
        _db = db;
        _invoices = invoices;
        _validator = validator;
        _request = request;
        _clock = clock;
    }

    private Guid CompanyId => _request.CompanyId ?? throw new ForbiddenException();

    public async Task<SalesSyncResponse> SyncAsync(SalesSyncRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var results = new List<SalesSyncResultDto>(request.Items.Count);
        foreach (var item in request.Items)
        {
            // A fresh context state per item: what an earlier item read or left behind after a rollback must not be reused.
            _db.ChangeTracker.Clear();
            results.Add(await OneAsync(item, cancellationToken));
        }

        return new SalesSyncResponse(results);
    }

    private async Task<SalesSyncResultDto> OneAsync(SalesSyncItemRequest item, CancellationToken cancellationToken)
    {
        // A replay gets the first answer, even when the device time has aged out meanwhile.
        if (await _db.SalesInvoices.AsNoTracking().FirstOrDefaultAsync(i => i.ClientId == item.ClientId, cancellationToken) is { } first)
        {
            return Accepted(item.ClientId, first);
        }

        var now = _clock.UtcNow;
        if (!DeviceTimeRule.IsAcceptable(item.DeviceCreatedAt, now))
        {
            return Refused(item.ClientId, SyncOutcome.Rejected, new ValidationFailedException(
                SyncRules.DeviceTimeOutOfRange, "deviceCreatedAt", "The device time is more than 5 minutes ahead or more than 7 days old."));
        }

        var validation = await _validator.ValidateAsync(item.Invoice, cancellationToken);
        if (!validation.IsValid)
        {
            return Refused(item.ClientId, SyncOutcome.Rejected, new ValidationFailedException(validation.Errors
                .GroupBy(f => ToCamelPath($"invoice.{f.PropertyName}"))
                .ToDictionary(g => g.Key, g => g.Select(f => f.ErrorMessage).ToArray())));
        }

        var today = await CompanyCalendar.TodayAsync(_db, CompanyId, now, cancellationToken);
        var deviceDay = await CompanyCalendar.TodayAsync(_db, CompanyId, item.DeviceCreatedAt, cancellationToken);
        var invoice = item.Invoice with { InvoiceDate = deviceDay < today ? deviceDay : today, DeviceCreatedAt = item.DeviceCreatedAt };
        try
        {
            var created = await _invoices.CreateSyncedAsync(
                invoice, new SalesSyncOrigin(item.ClientId, item.ProvisionalNumber.TrimToNull(), item.DeviceCreatedAt), cancellationToken);
            return Accepted(item.ClientId, created);
        }
        catch (AppException ex) when (ex is BusinessRuleException or ValidationFailedException or NotFoundException or ConflictException)
        {
            _db.ChangeTracker.Clear();
            return Refused(item.ClientId, ex is BusinessRuleException rule ? SyncRules.OutcomeOfRefusal(rule.Code) : SyncOutcome.Rejected, ex);
        }
    }

    private static SalesSyncResultDto Accepted(Guid clientId, SalesInvoice invoice) =>
        new(clientId, SyncOutcome.Accepted)
        {
            SalesInvoiceId = invoice.Id,
            Number = invoice.Number,
            CreatedAt = invoice.CreatedAt,
            DeviceCreatedAt = invoice.DeviceCreatedAt,
        };

    private static SalesSyncResultDto Accepted(Guid clientId, SalesInvoiceDto invoice) =>
        new(clientId, SyncOutcome.Accepted)
        {
            SalesInvoiceId = invoice.Id,
            Number = invoice.Number,
            CreatedAt = invoice.CreatedAt,
            DeviceCreatedAt = invoice.DeviceCreatedAt,
        };

    private static SalesSyncResultDto Refused(Guid clientId, SyncOutcome outcome, AppException refusal) =>
        new(clientId, outcome)
        {
            Code = refusal.Code,
            Problem = new SyncProblemDto(
                ProblemTypePrefix + refusal.Code,
                refusal switch { ValidationFailedException => "Validation failed", NotFoundException => "Not found", ConflictException => "Conflict", _ => "Business rule refused" },
                refusal switch { ValidationFailedException => 400, NotFoundException => 404, ConflictException => 409, _ => 422 },
                refusal.Code,
                Activity.Current?.Id ?? string.Empty)
            {
                Detail = refusal.Message,
                Errors = (refusal as ValidationFailedException)?.Errors ?? (refusal as BusinessRuleException)?.Errors,
                Extensions = (refusal as BusinessRuleException)?.Extensions is { } extensions ? new Dictionary<string, object>(extensions) : null,
            },
        };

    private static string ToCamelPath(string path) =>
        string.Join('.', path.Split('.').Select(s => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..]));
}
