using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.TestSupport;

using SkiaSharp;

using UglyToad.PdfPig;

using ZXing;
using ZXing.Common;

namespace Kalgee.IntegrationTests.Products;

/// <summary>Barcode images and label sheets (TS-019 steps 6 and 7, BE-061). Test data only.</summary>
[Trait("Batch", "WB-1.4.4")]
public sealed class BarcodeTests : ProductTestBase
{
    private const string LabelPdf = "/v1/barcode-labels/pdf";
    private const string Ean = "2000000000015";

    public BarcodeTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-120")]
    public async Task TenLabelsOfAProduct_AreOnePdfWithTenLabels()
    {
        var admin = await AsAsync(AshaId);
        var (product, _, _) = await ProductsAsync(admin);

        using var response = await PrintAsync(admin, new { items = new[] { new { productId = product, count = 10 } } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("labels-20261115.pdf", response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        using var pdf = PdfDocument.Open(await response.Content.ReadAsByteArrayAsync());
        var page = Assert.Single(pdf.GetPages());
        Assert.Equal(10, page.GetImages().Count());
        Assert.Equal(10, Occurrences(page.Text, Ean));
        Assert.Equal(10, Occurrences(page.Text, "100.00"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-163")]
    public async Task Barcodes_EncodeTheBarcodeElseTheSku_AndLabelsKeepTheirLimits()
    {
        var admin = await AsAsync(AshaId);
        var (ean, text, plain) = await ProductsAsync(admin);

        Assert.Equal((BarcodeFormat.EAN_13, Ean), await DecodeAsync(admin, ean, string.Empty));
        Assert.Equal((BarcodeFormat.CODE_128, "AB-12x"), await DecodeAsync(admin, text, string.Empty));
        Assert.Equal((BarcodeFormat.CODE_128, "PLAIN-1"), await DecodeAsync(admin, plain, "?symbology=auto&scale=2"));
        Assert.Equal((BarcodeFormat.CODE_128, Ean), await DecodeAsync(admin, ean, "?symbology=code128"));
        Assert.Equal((BarcodeFormat.QR_CODE, "AB-12x"), await DecodeAsync(admin, text, "?symbology=qr&scale=8"));
        using (var svg = await admin.GetAsync($"{Products}/{text}/barcode?symbology=qr&format=svg"))
        {
            Assert.Equal(HttpStatusCode.OK, svg.StatusCode);
            Assert.Equal("image/svg+xml", svg.Content.Headers.ContentType?.MediaType);
            Assert.Equal("max-age=300, private", svg.Headers.CacheControl?.ToString());
            Assert.StartsWith("<svg ", await svg.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        await ExpectProblemAsync(admin.GetAsync($"{Products}/{text}/barcode?symbology=ean13"), 422, "barcode-not-encodable");
        await ExpectProblemAsync(PrintAsync(admin, new { items = new[] { new { productId = text, count = 1 } }, symbology = "ean13" }), 422, "barcode-not-encodable");
        await ExpectInvalidAsync(admin.GetAsync($"{Products}/{ean}/barcode?scale=9"), "scale");
        await ExpectInvalidAsync(admin.GetAsync($"{Products}/{ean}/barcode?format=gif"), "format");
        await ExpectInvalidAsync(admin.GetAsync($"{Products}/{ean}/barcode?symbology=upc"), "symbology");

        using (var sheet = await PrintAsync(admin, new { items = new[] { new { productId = ean, count = 20 }, new { productId = plain, count = 10 } }, price = "selling" }))
        {
            Assert.Equal(HttpStatusCode.OK, sheet.StatusCode);
            using var pdf = PdfDocument.Open(await sheet.Content.ReadAsByteArrayAsync());
            Assert.Equal([24, 6], pdf.GetPages().Select(p => p.GetImages().Count()));
            Assert.Equal(30, pdf.GetPages().Sum(p => Occurrences(p.Text, "95.00")));
        }

        using (var roll = await PrintAsync(admin, new { items = new[] { new { productId = text, count = 3 } }, layout = "roll-50x25", symbology = "qr", price = "none", showName = false }))
        {
            Assert.Equal(HttpStatusCode.OK, roll.StatusCode);
            using var pdf = PdfDocument.Open(await roll.Content.ReadAsByteArrayAsync());
            Assert.Equal(3, pdf.NumberOfPages);
            Assert.All(pdf.GetPages(), p => Assert.Equal((1, "AB-12x"), (p.GetImages().Count(), p.Text)));
            // 50 x 25 mm in points.
            Assert.Equal((141.7, 70.9), (Math.Round(pdf.GetPage(1).Width, 1), Math.Round(pdf.GetPage(1).Height, 1)));
        }

        await ExpectInvalidAsync(PrintAsync(admin, new { items = new[] { new { productId = ean, count = 501 } } }), "items[0].count");
        await ExpectInvalidAsync(PrintAsync(admin, new { items = new[] { new { productId = ean, count = 500 }, new { productId = text, count = 500 }, new { productId = plain, count = 1 } } }), "items");
        await ExpectInvalidAsync(PrintAsync(admin, new { items = Array.Empty<object>() }), "items");
        await ExpectInvalidAsync(PrintAsync(admin, new { items = new[] { new { productId = ean, count = 500 }, new { productId = ean, count = 1 } } }), "items");
        await ExpectInvalidAsync(PrintAsync(admin, new { items = (object?)null }), "items");

        var other = await AsAsync(ChitraId);
        await ExpectProblemAsync(other.GetAsync($"{Products}/{ean}/barcode"), 404, "not-found");
        await ExpectProblemAsync(PrintAsync(other, new { items = new[] { new { productId = ean, count = 1 } } }), 404, "not-found");
        var stranger = await StaffWithAsync("stock:view");
        await ExpectProblemAsync(stranger.GetAsync($"{Products}/{ean}/barcode"), 403, "forbidden");
        await ExpectProblemAsync(PrintAsync(stranger, new { items = new[] { new { productId = ean, count = 1 } } }), 403, "forbidden");
    }

    private static Task<HttpResponseMessage> PrintAsync(HttpClient client, object body) => client.PostAsJsonAsync(LabelPdf, body);

    /// <summary>Three products of company A: with an EAN-13 barcode, with a text barcode, and with none.</summary>
    private static async Task<(Guid Ean, Guid Text, Guid Plain)> ProductsAsync(HttpClient admin)
    {
        var unit = await UnitAsync(admin);
        await SetDefaultsAsync(admin, 6);
        var category = await CategoryAsync(admin);
        async Task<Guid> Create(string sku, string? barcode)
        {
            var body = Body(unit, category, sku, "A sample item with a long name that has to be cut to fit " + sku);
            body["barcode"] = barcode;
            return IdOf(await CreateProductAsync(admin, body));
        }

        return (await Create("SKU-1", Ean), await Create("SKU-2", "AB-12x"), await Create("PLAIN-1", null));
    }

    /// <summary>Reads the PNG back with a scanner library: what a shop scanner would see.</summary>
    private static async Task<(BarcodeFormat Format, string Text)> DecodeAsync(HttpClient client, Guid productId, string query)
    {
        using var response = await client.GetAsync($"{Products}/{productId}/barcode{query}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        using var bitmap = SKBitmap.Decode(await response.Content.ReadAsByteArrayAsync());
        var grey = bitmap.Pixels.Select(p => p.Red).ToArray();
        var source = new RGBLuminanceSource(grey, bitmap.Width, bitmap.Height, RGBLuminanceSource.BitmapFormat.Gray8);
        var result = new MultiFormatReader().decode(new BinaryBitmap(new HybridBinarizer(source)));
        Assert.NotNull(result);
        return (result.BarcodeFormat, result.Text);
    }

    private static int Occurrences(string text, string part) => (text.Length - text.Replace(part, string.Empty, StringComparison.Ordinal).Length) / part.Length;
}
