using Kalgee.Application.Common.Errors;
using Kalgee.Application.Files;

using SkiaSharp;

namespace Kalgee.Infrastructure.Files;

/// <summary>
/// Makes the WebP renditions of an uploaded image with SkiaSharp (OQ-39). The size is read from the header before any pixel is
/// decoded, so a 30-megapixel upload is refused without the memory it would cost.
/// </summary>
// SkiaSharp does not annotate its null returns (a codec, bitmap or image it cannot make is null), so CA1508 sees dead checks.
#pragma warning disable CA1508
internal sealed class SkiaImageProcessor : IImageProcessor
{
    private const int WebpQuality = 80;

    public IReadOnlyList<byte[]> RenderWebp(byte[] content, long maxPixels, IReadOnlyList<int> longestSides)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(longestSides);
        using var data = SKData.CreateCopy(content);
        using var codec = SKCodec.Create(data) ?? throw Unreadable();
        var size = codec.Info;
        if (size.Width <= 0 || size.Height <= 0)
        {
            throw Unreadable();
        }

        if ((long)size.Width * size.Height > maxPixels)
        {
            throw new BusinessRuleException(ImageRenditionService.TooLarge, "The image has too many pixels. Use one of at most 24 megapixels.");
        }

        using var decoded = SKBitmap.Decode(codec) ?? throw Unreadable();
        // A phone photo is stored sideways with an EXIF orientation: the renditions are made upright, as a browser shows the original.
        using var upright = Orient(decoded, codec.EncodedOrigin);
        var bitmap = upright ?? decoded;
        var renditions = new List<byte[]>(longestSides.Count);
        foreach (var side in longestSides)
        {
            renditions.Add(Encode(bitmap, side));
        }

        return renditions;
    }

    /// <summary>The bitmap turned or mirrored to be upright; null when its orientation is already the normal one.</summary>
    private static SKBitmap? Orient(SKBitmap source, SKEncodedOrigin origin)
    {
        float w = source.Width, h = source.Height;
        // Rows are the matrix of x' = a*x + b*y + c and y' = d*x + e*y + f, which moves a source pixel to its upright place.
        var (a, b, c, d, e, f) = origin switch
        {
            SKEncodedOrigin.TopRight => (-1f, 0f, w, 0f, 1f, 0f),
            SKEncodedOrigin.BottomRight => (-1f, 0f, w, 0f, -1f, h),
            SKEncodedOrigin.BottomLeft => (1f, 0f, 0f, 0f, -1f, h),
            SKEncodedOrigin.LeftTop => (0f, 1f, 0f, 1f, 0f, 0f),
            SKEncodedOrigin.RightTop => (0f, -1f, h, 1f, 0f, 0f),
            SKEncodedOrigin.RightBottom => (0f, -1f, h, -1f, 0f, w),
            SKEncodedOrigin.LeftBottom => (0f, 1f, 0f, -1f, 0f, w),
            _ => default,
        };
        if (a == 0 && b == 0)
        {
            return null;
        }

        var swapped = b != 0;
        var target = new SKBitmap(swapped ? source.Height : source.Width, swapped ? source.Width : source.Height);
        using var canvas = new SKCanvas(target);
        canvas.SetMatrix(new SKMatrix(a, b, c, d, e, f, 0, 0, 1));
        canvas.DrawBitmap(source, 0, 0);
        return target;
    }

    /// <summary>The bitmap scaled down to a longest side of <paramref name="side"/>; never enlarged.</summary>
    private static byte[] Encode(SKBitmap bitmap, int side)
    {
        var scale = Math.Min(1d, (double)side / Math.Max(bitmap.Width, bitmap.Height));
        var width = Math.Max(1, (int)Math.Round(bitmap.Width * scale));
        var height = Math.Max(1, (int)Math.Round(bitmap.Height * scale));
        using var resized = bitmap.Resize(new SKImageInfo(width, height), new SKSamplingOptions(SKCubicResampler.Mitchell)) ?? throw Unreadable();
        using var image = SKImage.FromBitmap(resized);
        using var encoded = image.Encode(SKEncodedImageFormat.Webp, WebpQuality) ?? throw Unreadable();
        return encoded.ToArray();
    }

    private static BusinessRuleException Unreadable() => new(ImageRenditionService.Unreadable, "The image could not be read.");
}
#pragma warning restore CA1508
