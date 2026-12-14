using Kalgee.Application.Common.Errors;

namespace Kalgee.Application.Files;

/// <summary>The smaller versions a product image is stored with.</summary>
public enum ImageSize
{
    Original,
    Thumb,
    Medium,
}

/// <summary>Decodes an image once and makes its renditions (TS-016 step 7, OQ-39). The library behind it is Infrastructure's.</summary>
public interface IImageProcessor
{
    /// <summary>
    /// One WebP per longest side, in the order of <paramref name="longestSides"/>, each at most that wide or high. The size is read
    /// before the pixels are, so an image over <paramref name="maxPixels"/> is never decoded.
    /// </summary>
    /// <exception cref="BusinessRuleException">With code <c>image-too-large</c> or <c>image-unreadable</c>.</exception>
    IReadOnlyList<byte[]> RenderWebp(byte[] content, long maxPixels, IReadOnlyList<int> longestSides);

    /// <summary>
    /// The image decoded, turned upright and written again in its own format, so that nothing but its pixels remains (SEC-BE-025),
    /// with less quality or a smaller size until it is at most <paramref name="maxBytes"/>.
    /// </summary>
    /// <exception cref="BusinessRuleException">With code <c>image-too-large</c> or <c>image-unreadable</c>.</exception>
    byte[] Reencode(byte[] content, long maxPixels, int maxBytes);
}

/// <summary>The two renditions of a product image, 160 and 800 px (REQ-126), stored beside the original as <c>&lt;key&gt;_160</c> and <c>&lt;key&gt;_800</c>.</summary>
public sealed class ImageRenditionService
{
    public const string TooLarge = "image-too-large";
    public const string Unreadable = "image-unreadable";
    public const int ThumbSide = 160;
    public const int MediumSide = 800;
    public const long MaxPixels = 24_000_000;

    private readonly IImageProcessor _processor;

    public ImageRenditionService(IImageProcessor processor)
    {
        _processor = processor;
    }

    public static string KeyOf(string storageKey, ImageSize size) => size switch
    {
        ImageSize.Thumb => $"{storageKey}_{ThumbSide}",
        ImageSize.Medium => $"{storageKey}_{MediumSide}",
        _ => storageKey,
    };

    /// <summary>The storage keys of both renditions of a file.</summary>
    public static IReadOnlyList<string> RenditionKeys(string storageKey) => [KeyOf(storageKey, ImageSize.Thumb), KeyOf(storageKey, ImageSize.Medium)];

    public byte[] Reencode(byte[] content, int maxBytes) => _processor.Reencode(content, MaxPixels, maxBytes);

    public (byte[] Thumb, byte[] Medium) Create(byte[] content)
    {
        var renditions = _processor.RenderWebp(content, MaxPixels, [ThumbSide, MediumSide]);
        return (renditions[0], renditions[1]);
    }
}
