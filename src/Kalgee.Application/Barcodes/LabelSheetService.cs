using System.Globalization;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Stock;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Barcodes;

public sealed record LabelSheet(ReadOnlyMemory<byte> Content, string FileName);

/// <summary>The printable label PDF (TS-019 step 7). Nothing is stored and label stock does not change (OQ-44).</summary>
public sealed class LabelSheetService
{
    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IClock _clock;
    private readonly ILabelSheetRenderer _renderer;

    public LabelSheetService(IAppDbContext db, ITenantContext tenant, IClock clock, ILabelSheetRenderer renderer)
    {
        _db = db;
        _tenant = tenant;
        _clock = clock;
        _renderer = renderer;
    }

    /// <summary>The request has passed its validator; a product that is not the company's is "not found".</summary>
    public async Task<LabelSheet> PrintAsync(BarcodeLabelRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var companyId = _tenant.CompanyId ?? throw new NotFoundException();
        var ids = request.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await _db.Products.AsNoTracking().Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);
        if (products.Count != ids.Count)
        {
            throw new NotFoundException();
        }

        var runs = request.Items.Select(item =>
        {
            var product = products[item.ProductId];
            var value = product.Barcode ?? product.Sku;
            var price = request.Price switch
            {
                LabelPrice.Mrp => "MRP Rs. " + product.Mrp.ToString("0.00", CultureInfo.InvariantCulture),
                LabelPrice.Selling => "Price Rs. " + product.SellingPrice.ToString("0.00", CultureInfo.InvariantCulture),
                _ => null,
            };
            return new LabelRun(request.ShowName ? product.Name : null, BarcodeService.Resolve(request.Symbology, value), value, price, item.Count);
        }).ToList();

        var today = await CompanyCalendar.TodayAsync(_db, companyId, _clock.UtcNow, cancellationToken);
        return new LabelSheet(
            _renderer.Render(request.Layout, runs), $"labels-{today.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}.pdf");
    }
}
