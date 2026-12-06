using Kalgee.Application.Audit;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Tax;

/// <summary>The record of tax rate changes: written with a change of the default, read as its history (TS-014 steps 5 and 7).</summary>
[AllowCrossTenantQuery("The names of those who changed the rates of the company's own rows; a Super Admin 'logged in as' it has no company.")]
public sealed class TaxRateChangeService
{
    private readonly IAppDbContext _db;
    private readonly IProductTaxRates _products;
    private readonly IClock _clock;
    private readonly RequestContext _request;

    public TaxRateChangeService(IAppDbContext db, IProductTaxRates products, IClock clock, RequestContext request)
    {
        _db = db;
        _products = products;
        _clock = clock;
        _request = request;
    }

    /// <summary>
    /// Lets the products on the default follow and adds the record of the change; the caller saves and commits, in the
    /// transaction of the change itself. Returns the number of products that followed.
    /// </summary>
    public async Task<int> RecordDefaultChangeAsync(GstRates? oldRates, GstRates newRates, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(newRates);
        var productsAffected = await _products.FollowDefaultAsync(oldRates, newRates, cancellationToken);
        _db.TaxRateChanges.Add(new TaxRateChange
        {
            Scope = TaxRateChangeScope.Default,
            Source = TaxRateChangeSource.Manual,
            OldCgst = oldRates?.Cgst,
            OldSgst = oldRates?.Sgst,
            OldIgst = oldRates?.Igst,
            NewCgst = newRates.Cgst,
            NewSgst = newRates.Sgst,
            NewIgst = newRates.Igst,
            ProductsAffected = productsAffected,
            ChangedBy = _request.UserId,
            ViaImpersonation = _request.ViaImpersonation,
            ChangedAt = _clock.UtcNow,
        });
        return productsAffected;
    }

    /// <summary>TS-014.Q4: newest first, always bounded by a date range, as the logs are.</summary>
    public async Task<PageResult<TaxRateChangeDto>> ListAsync(TaxRateChangeQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var (from, to) = AuditQueryService.Range(_clock.UtcNow, query.From, query.To);
        var changes = _db.TaxRateChanges.AsNoTracking().Where(c => c.ChangedAt >= from);
        if (to is { } end)
        {
            changes = changes.Where(c => c.ChangedAt < end);
        }

        if (!string.IsNullOrEmpty(query.Scope))
        {
            var scope = query.Scope switch
            {
                "default" => TaxRateChangeScope.Default,
                "product" => TaxRateChangeScope.Product,
                _ => throw new ValidationFailedException("scope", "scope is default or product."),
            };
            changes = changes.Where(c => c.Scope == scope);
        }

        var total = await changes.LongCountAsync(cancellationToken);
        var rows = await changes.OrderByDescending(c => c.ChangedAt).ThenByDescending(c => c.Id)
            .Skip(page.Skip).Take(page.PageSize).ToListAsync(cancellationToken);
        var userIds = rows.Where(r => r.ChangedBy != null).Select(r => r.ChangedBy!.Value).Distinct().ToList();
        var names = await _db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName, cancellationToken);
        return PageResult<TaxRateChangeDto>.From([.. rows.Select(r => ToDto(r, names))], page, total);
    }

    private static TaxRateChangeDto ToDto(TaxRateChange change, Dictionary<Guid, string> names) =>
        new(change.Id, change.Scope, change.Source, new GstRatesDto(change.NewCgst, change.NewSgst, change.NewIgst), change.ProductsAffected, change.ChangedAt)
        {
            ProductId = change.ProductId,
            OldRates = change is { OldCgst: { } cgst, OldSgst: { } sgst, OldIgst: { } igst } ? new GstRatesDto(cgst, sgst, igst) : null,
            ChangedById = change.ChangedBy,
            ChangedByName = change.ChangedBy is { } id ? names.GetValueOrDefault(id) : null,
            ViaImpersonation = change.ViaImpersonation,
        };
}
