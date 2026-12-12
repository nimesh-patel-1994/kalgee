using System.Globalization;
using System.Text;

using Kalgee.Application.Barcodes;

using SkiaSharp;

using ZXing;
using ZXing.Common;

namespace Kalgee.Infrastructure.Barcodes;

/// <summary>Barcodes encoded by ZXing.Net (Apache-2.0, OQ-43) and drawn here as PNG (SkiaSharp) or SVG, quiet zone included.</summary>
public sealed class ZxingBarcodeRenderer : IBarcodeRenderer
{
    /// <summary>Bar height of the linear codes, in modules.</summary>
    private const int BarHeight = 50;

    public byte[] Png(Symbology symbology, string value, int scale)
    {
        var (matrix, rows) = Encode(symbology, value);
        using var bitmap = new SKBitmap(new SKImageInfo(matrix.Width * scale, rows * scale, SKColorType.Gray8, SKAlphaType.Opaque));
        using (var canvas = new SKCanvas(bitmap))
        using (var black = new SKPaint { Color = SKColors.Black, IsAntialias = false })
        {
            canvas.Clear(SKColors.White);
            foreach (var (x, y, width, height) in DarkRuns(matrix, rows))
            {
                canvas.DrawRect(x * scale, y * scale, width * scale, height * scale, black);
            }
        }

        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    public string Svg(Symbology symbology, string value)
    {
        var (matrix, rows) = Encode(symbology, value);
        var path = new StringBuilder();
        foreach (var (x, y, width, height) in DarkRuns(matrix, rows))
        {
            path.Append(CultureInfo.InvariantCulture, $"M{x} {y}h{width}v{height}h-{width}z");
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"""<svg xmlns="http://www.w3.org/2000/svg" width="{matrix.Width * 3}" height="{rows * 3}" viewBox="0 0 {matrix.Width} {rows}" shape-rendering="crispEdges"><rect width="100%" height="100%" fill="#fff"/><path d="{path}" fill="#000"/></svg>""");
    }

    /// <summary>The modules of the code and how many module rows the picture has: a linear code is one row drawn tall.</summary>
    internal static (BitMatrix Matrix, int Rows) Encode(Symbology symbology, string value)
    {
        var format = symbology switch
        {
            Symbology.Code128 => BarcodeFormat.CODE_128,
            Symbology.Ean13 => BarcodeFormat.EAN_13,
            Symbology.Qr => BarcodeFormat.QR_CODE,
            _ => throw new ArgumentOutOfRangeException(nameof(symbology), symbology, "The symbology has to be resolved."),
        };
        // Size 0 gives one dot for each module.
        var matrix = new MultiFormatWriter().encode(value, format, 0, 0);
        return (matrix, symbology == Symbology.Qr ? matrix.Height : BarHeight);
    }

    private static IEnumerable<(int X, int Y, int Width, int Height)> DarkRuns(BitMatrix matrix, int rows)
    {
        var tall = rows == matrix.Height ? 1 : rows;
        for (var y = 0; y < matrix.Height; y++)
        {
            for (var x = 0; x < matrix.Width; x++)
            {
                var start = x;
                while (x < matrix.Width && matrix[x, y])
                {
                    x++;
                }

                if (x > start)
                {
                    yield return (start, y, x - start, tall);
                }
            }
        }
    }
}
