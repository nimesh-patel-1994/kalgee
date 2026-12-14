using Kalgee.Application.Common.Errors;
using Kalgee.Application.Files;

namespace Kalgee.UnitTests.Products;

/// <summary>The renditions of a product image: their keys and what is asked of the image library (TS-016 step 7, BE-069).</summary>
[Trait("Batch", "WB-1.4.1")]
[Trait("Scenario", "BE-T-152")]
public sealed class ImageRenditionServiceTests
{
    [Fact]
    public void TheRenditionsAreKeptBesideTheOriginal_UnderTheirLongestSide()
    {
        Assert.Equal("files/a/b", ImageRenditionService.KeyOf("files/a/b", ImageSize.Original));
        Assert.Equal("files/a/b_160", ImageRenditionService.KeyOf("files/a/b", ImageSize.Thumb));
        Assert.Equal("files/a/b_800", ImageRenditionService.KeyOf("files/a/b", ImageSize.Medium));
        Assert.Equal(["files/a/b_160", "files/a/b_800"], ImageRenditionService.RenditionKeys("files/a/b"));
    }

    [Fact]
    public void TheProcessorIsAskedForBothSizes_WithTheMegapixelLimit()
    {
        var processor = new Recording();

        var (thumb, medium) = new ImageRenditionService(processor).Create([1, 2, 3]);

        Assert.Equal(24_000_000L, processor.MaxPixels);
        Assert.Equal([160, 800], processor.Sides);
        Assert.Equal([(byte)160], thumb);
        Assert.Equal([(byte)(800 % 256)], medium);
    }

    [Fact]
    public void AnImageTheProcessorRefuses_IsRefusedWithItsCode()
    {
        var service = new ImageRenditionService(new Refusing());

        var problem = Assert.Throws<BusinessRuleException>(() => service.Create([1]));

        Assert.Equal(ImageRenditionService.TooLarge, problem.Code);
    }

    private sealed class Recording : IImageProcessor
    {
        public byte[] Reencode(byte[] content, long maxPixels, int maxBytes) => content;

        public long MaxPixels { get; private set; }

        public IReadOnlyList<int> Sides { get; private set; } = [];

        public IReadOnlyList<byte[]> RenderWebp(byte[] content, long maxPixels, IReadOnlyList<int> longestSides)
        {
            MaxPixels = maxPixels;
            Sides = longestSides;
            return [.. longestSides.Select(side => new[] { (byte)(side % 256) })];
        }
    }

    private sealed class Refusing : IImageProcessor
    {
        public byte[] Reencode(byte[] content, long maxPixels, int maxBytes) => content;

        public IReadOnlyList<byte[]> RenderWebp(byte[] content, long maxPixels, IReadOnlyList<int> longestSides) =>
            throw new BusinessRuleException(ImageRenditionService.TooLarge, "Too many pixels.");
    }
}
