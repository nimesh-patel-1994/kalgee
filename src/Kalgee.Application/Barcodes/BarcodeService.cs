using System.Text;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Products;
using Kalgee.Domain.Products;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Barcodes;

public sealed record BarcodeImage(ReadOnlyMemory<byte> Content, string ContentType);

/// <summary>The barcode image of a product (TS-019 step 6): its barcode, else its SKU.</summary>
public sealed class BarcodeService
{
    public const int DefaultScale = 3;
    public const int MaxScale = 8;

    private readonly IAppDbContext _db;
    private readonly IBarcodeRenderer _renderer;

    public BarcodeService(IAppDbContext db, IBarcodeRenderer renderer)
    {
        _db = db;
        _renderer = renderer;
    }

    /// <summary>Auto is EAN-13 for a valid 13-digit GS1 number, else Code 128; EAN-13 asked for anything else is refused.</summary>
    public static Symbology Resolve(Symbology asked, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var isEan13 = value.Length == 13 && Barcode.IsGs1Length(value) && Barcode.HasValidCheckDigit(value);
        return asked switch
        {
            Symbology.Auto => isEan13 ? Symbology.Ean13 : Symbology.Code128,
            Symbology.Ean13 when !isEan13 => throw new BusinessRuleException(
                ProductProblemCodes.BarcodeNotEncodable, $"'{value}' is not a valid 13-digit number, so it cannot be an EAN-13 barcode."),
            _ => asked,
        };
    }

    /// <summary>The query values of the contract; empty values take the defaults.</summary>
    public async Task<BarcodeImage> GetAsync(Guid productId, string? symbology, string? format, int? scale, CancellationToken cancellationToken)
    {
        Symbology asked = symbology switch
        {
            null or "" or "auto" => Symbology.Auto,
            "code128" => Symbology.Code128,
            "ean13" => Symbology.Ean13,
            "qr" => Symbology.Qr,
            _ => throw new ValidationFailedException("symbology", "symbology is auto, code128, ean13 or qr."),
        };
        var svg = format switch
        {
            null or "" or "png" => false,
            "svg" => true,
            _ => throw new ValidationFailedException("format", "format is png or svg."),
        };
        if (scale is < 1 or > MaxScale)
        {
            throw new ValidationFailedException("scale", $"scale is 1 to {MaxScale}.");
        }

        var product = await _db.Products.AsNoTracking().Where(p => p.Id == productId)
            .Select(p => new { p.Barcode, p.Sku })
            .FirstOrDefaultAsync(cancellationToken) ?? throw new NotFoundException();
        var value = product.Barcode ?? product.Sku;
        var resolved = Resolve(asked, value);
        return svg
            ? new BarcodeImage(Encoding.UTF8.GetBytes(_renderer.Svg(resolved, value)), "image/svg+xml")
            : new BarcodeImage(_renderer.Png(resolved, value, scale ?? DefaultScale), "image/png");
    }
}
