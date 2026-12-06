using System.Net;
using System.Net.Http.Json;

using Kalgee.IntegrationTests.TestSupport;

using SkiaSharp;

namespace Kalgee.IntegrationTests.Products;

/// <summary>Product images: upload with renditions, the order and the sharing rules (TS-016 step 7, BE-069, REQ-126).</summary>
[Trait("Batch", "WB-1.4.1")]
[Trait("Scenario", "BE-T-152")]
public sealed class ProductImageTests : ProductTestBase
{
    public ProductImageTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    public async Task AnUpload_StoresTheOriginalAndTwoSmallerWebpVersions_AndSizeSelectsThem()
    {
        var admin = await AsAsync(AshaId);
        var original = TestImages.Noise(1200, 1200);
        Assert.InRange(original.Length, 1_000_000, 2 * 1024 * 1024);

        using var form = Upload(original, "big.png", "product-image");
        var file = await ExpectAsync(admin.PostAsync(Files, form), HttpStatusCode.Created);
        var id = IdOf(file);

        Assert.Equal(("product-image", "image/png", original.Length), (Str(file, "purpose"), Str(file, "contentType"), file.GetProperty("sizeBytes").GetInt32()));
        Assert.Equal("1", await ScalarAsync($"select count(*)::text from files where id = '{id}' and has_renditions"));
        var key = Directory.EnumerateFiles(Factory.StorageRoot, "*", SearchOption.AllDirectories).Where(p => Path.GetFileName(p).StartsWith(id.ToString("N"), StringComparison.Ordinal)).Select(Path.GetFileName).Order().ToList();
        Assert.Equal(3, key.Count);

        Assert.Equal(original, await admin.GetByteArrayAsync($"{Files}/{id}"));
        Assert.Equal(original, await admin.GetByteArrayAsync($"{Files}/{id}?size=original"));
        var thumb = await admin.GetAsync($"{Files}/{id}?size=thumb");
        Assert.Equal("image/webp", thumb.Content.Headers.ContentType?.MediaType);
        var (thumbWidth, thumbHeight) = Dimensions(await thumb.Content.ReadAsByteArrayAsync());
        Assert.True(thumbWidth <= 160 && thumbHeight <= 160 && Math.Max(thumbWidth, thumbHeight) == 160, $"{thumbWidth} x {thumbHeight}");
        var medium = Dimensions(await admin.GetByteArrayAsync($"{Files}/{id}?size=medium"));
        Assert.Equal(800, Math.Max(medium.Width, medium.Height));
        await ExpectProblemAsync(admin.GetAsync($"{Files}/{id}?size=huge"), 400, "validation-failed");

        // A photo has no renditions: every size returns the original.
        using var avatarForm = Upload(Png(2048));
        var avatar = IdOf(await ExpectAsync(admin.PostAsync(Files, avatarForm), HttpStatusCode.Created));
        Assert.Equal(2048, (await admin.GetByteArrayAsync($"{Files}/{avatar}?size=thumb")).Length);

        // Another company does not see it, nor its renditions.
        await ExpectProblemAsync((await AsAsync(ChitraId)).GetAsync($"{Files}/{id}?size=thumb"), 404, "not-found");
    }

    [Fact]
    public async Task APhotoStoredSideways_GetsUprightRenditions_WhileTheOriginalIsKept()
    {
        var admin = await AsAsync(AshaId);
        var original = Orientation6Jpeg(300, 100);
        Assert.Equal((300, 100), Dimensions(original));

        using var form = Upload(original, "phone.jpg", "product-image");
        var id = IdOf(await ExpectAsync(admin.PostAsync(Files, form), HttpStatusCode.Created));

        // Orientation 6 is a quarter turn: the 300 x 100 pixels show a picture 100 wide and 300 high.
        Assert.Equal((53, 160), Dimensions(await admin.GetByteArrayAsync($"{Files}/{id}?size=thumb")));
        Assert.Equal((100, 300), Dimensions(await admin.GetByteArrayAsync($"{Files}/{id}?size=medium")));
        Assert.Equal(original, await admin.GetByteArrayAsync($"{Files}/{id}?size=original"));
    }

    [Fact]
    public async Task TooBig_TooManyPixels_Unreadable_AndNoPermission_AreRefused_AndLeaveNothingStored()
    {
        var admin = await AsAsync(AshaId);
        var before = Directory.Exists(Factory.StorageRoot) ? Directory.EnumerateFiles(Factory.StorageRoot, "*", SearchOption.AllDirectories).Count() : 0;

        using (var big = Upload(Png(3 * 1024 * 1024), "huge.png", "product-image"))
        {
            var problem = await ExpectAsync(admin.PostAsync(Files, big), HttpStatusCode.RequestEntityTooLarge);
            Assert.Equal("payload-too-large", Str(problem, "code"));
            Assert.Equal(2 * 1024 * 1024, problem.GetProperty("maxBytes").GetInt32());
        }

        // 30 megapixels in a few kilobytes: refused from the header, without decoding it.
        var flat = TestImages.Flat(6000, 5000);
        Assert.True(flat.Length < 2 * 1024 * 1024, $"{flat.Length} bytes");
        using (var wide = Upload(flat, "wide.png", "product-image"))
        {
            await ExpectProblemAsync(admin.PostAsync(Files, wide), 422, "image-too-large");
        }

        using (var broken = Upload(Png(1024), "broken.png", "product-image"))
        {
            await ExpectProblemAsync(admin.PostAsync(Files, broken), 422, "image-unreadable");
        }

        var after = Directory.Exists(Factory.StorageRoot) ? Directory.EnumerateFiles(Factory.StorageRoot, "*", SearchOption.AllDirectories).Count() : 0;
        Assert.Equal(before, after);
        Assert.Equal("0", await ScalarAsync("select count(*)::text from files where purpose = 'product-image'"));

        // Staff need products:create or products:edit; view is not enough, and the Super Admin has no company.
        var viewer = await StaffWithAsync("products:view");
        using (var form = Upload(TestImages.Noise(40, 40), "small.png", "product-image"))
        {
            await ExpectProblemAsync(viewer.PostAsync(Files, form), 403, "forbidden");
        }

        var creator = await StaffWithAsync("products:create");
        using (var form = Upload(TestImages.Noise(40, 40), "small.png", "product-image"))
        {
            Assert.Equal(HttpStatusCode.Created, (await creator.PostAsync(Files, form)).StatusCode);
        }

        using var labelForm = Upload(TestImages.Noise(40, 40), "design.png", "label-design");
        await ExpectProblemAsync(admin.PostAsync(Files, labelForm), 400, "validation-failed");
    }

    [Fact]
    public async Task TheImagesOfAProduct_AreSetInOrder_MaxEight_OwnedByOneProduct_AndOfThisCompany()
    {
        var admin = await AsAsync(AshaId);
        var unit = await UnitAsync(admin);
        var category = await CategoryAsync(admin);
        await SetDefaultsAsync(admin, 6);
        var product = await CreateProductAsync(admin, Body(unit, category));
        var second = await CreateProductAsync(admin, Body(unit, category, "SKU-2"));
        var files = new List<Guid>();
        for (var i = 0; i < 9; i++)
        {
            files.Add(await UploadImageAsync(admin, TestImages.Noise(30 + i, 30)));
        }

        var route = $"{Products}/{IdOf(product)}/images";
        var three = await ExpectAsync(admin.PutAsJsonAsync(route, new { fileIds = files.Take(3), version = VersionOf(product) }), HttpStatusCode.OK);
        Assert.Equal(files.Take(3), Images(three));
        Assert.Equal([0, 1, 2], three.GetProperty("images").EnumerateArray().Select(i => i.GetProperty("sortOrder").GetInt32()));
        Assert.Equal("image/png", Str(three.GetProperty("images")[0], "contentType"));
        Assert.NotEqual(VersionOf(product), VersionOf(three));

        // Reordered, one removed and one added; the first is the main image of the list.
        var reordered = new[] { files[2], files[0], files[3] };
        var again = await ExpectAsync(admin.PutAsJsonAsync(route, new { fileIds = reordered, version = VersionOf(three) }), HttpStatusCode.OK);
        Assert.Equal(reordered, Images(again));
        var listed = (await ItemsAsync(admin, $"{Products}?q=SKU-1")).Single();
        Assert.Equal(files[2].ToString(), Str(listed, "mainImageFileId"));
        await ExpectProblemAsync(admin.PutAsJsonAsync(route, new { fileIds = reordered, version = VersionOf(three) }), 409, "conflict-version");

        // The audit trail lists the files on the product.
        var audit = (await AuditRowsAsync()).Where(a => a.EntityType == "product" && a.EntityId == IdOf(product) && a.Action == "update").ToList();
        Assert.NotEmpty(audit);
        Assert.Contains(audit, a => a.Changes!.Contains("imageFileIds", StringComparison.Ordinal));

        // A file used by another product, and a ninth file.
        await ExpectProblemAsync(admin.PutAsJsonAsync($"{Products}/{IdOf(second)}/images", new { fileIds = new[] { files[0] }, version = VersionOf(second) }), 409, "image-in-use");
        await ExpectInvalidAsync(admin.PutAsJsonAsync(route, new { fileIds = files, version = VersionOf(again) }), "fileIds");
        await ExpectInvalidAsync(admin.PutAsJsonAsync(route, new { fileIds = new[] { files[0], files[0] }, version = VersionOf(again) }), "fileIds");

        // A file of another company, an avatar and a missing file are not found.
        var other = await AsAsync(ChitraId);
        var foreign = await UploadImageAsync(other, TestImages.Noise(35, 35));
        await ExpectProblemAsync(admin.PutAsJsonAsync(route, new { fileIds = new[] { foreign }, version = VersionOf(again) }), 404, "not-found");
        await ExpectProblemAsync(admin.PutAsJsonAsync(route, new { fileIds = new[] { Guid.NewGuid() }, version = VersionOf(again) }), 404, "not-found");
        var avatar = await UploadAsync(admin);
        await ExpectProblemAsync(admin.PutAsJsonAsync(route, new { fileIds = new[] { avatar }, version = VersionOf(again) }), 404, "not-found");

        // An empty list clears them; the file is free for the other product.
        var cleared = await ExpectAsync(admin.PutAsJsonAsync(route, new { fileIds = Array.Empty<Guid>(), version = VersionOf(again) }), HttpStatusCode.OK);
        Assert.Empty(Images(cleared));
        await ExpectAsync(admin.PutAsJsonAsync($"{Products}/{IdOf(second)}/images", new { fileIds = new[] { files[0] }, version = VersionOf(second) }), HttpStatusCode.OK);

        // An editor may set images, a viewer may not.
        var viewer = await StaffWithAsync("products:view");
        await ExpectProblemAsync(viewer.PutAsJsonAsync(route, new { fileIds = Array.Empty<Guid>(), version = 0 }), 403, "forbidden");
    }

    private static List<Guid> Images(System.Text.Json.JsonElement product) =>
        [.. product.GetProperty("images").EnumerateArray().Select(i => i.GetProperty("fileId").GetGuid())];

    /// <summary>A generated JPEG with an EXIF segment that says "rotate a quarter turn clockwise" (orientation 6).</summary>
    private static byte[] Orientation6Jpeg(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.SteelBlue);
        using var image = SKImage.FromBitmap(bitmap);
        var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, 90).ToArray();
        byte[] exif =
        [
            0xFF, 0xE1, 0x00, 0x22, // APP1, 34 bytes with the length itself
            (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0,
            (byte)'M', (byte)'M', 0x00, 0x2A, 0x00, 0x00, 0x00, 0x08, // big-endian TIFF header, first IFD at 8
            0x00, 0x01, // one entry
            0x01, 0x12, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, 0x06, 0x00, 0x00, // Orientation, SHORT, 1 value: 6
            0x00, 0x00, 0x00, 0x00, // no next IFD
        ];
        return [.. jpeg.Take(2), .. exif, .. jpeg.Skip(2)];
    }

    private static (int Width, int Height) Dimensions(byte[] image)
    {
        using var codec = SKCodec.Create(new MemoryStream(image));
        Assert.NotNull(codec);
        return (codec.Info.Width, codec.Info.Height);
    }
}
