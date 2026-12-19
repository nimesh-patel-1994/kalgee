using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Kalgee.Application.Common;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

using SkiaSharp;

using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

using ZXing;
using ZXing.Common;

namespace Kalgee.IntegrationTests.Sales;

/// <summary>Invoice PDF, share links, the anonymous shared PDF and the invoice email (TS-031). Test data only.</summary>
[Trait("Batch", "WB-2.2.2")]
public sealed class InvoiceDocumentTests : SalesTestBase
{
    private const string Settings = "/v1/company/settings";
    private const string Profile = "/v1/company/profile";
    private const string AccountNumber = "000123456789";

    private readonly string _masterKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public InvoiceDocumentTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected override void Configure(ApiFactory factory)
    {
        base.Configure(factory);
        factory.Settings["Secrets:MasterKey"] = _masterKey;
    }

    [Fact]
    [Trait("Scenario", "BE-T-205")]
    public async Task TheA4Invoice_HoldsTheGstFields_ForEveryKindOfSale()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "PDF-1", Held("B1", 50));
        var local = await CustomerAsync(admin, "Local Traders", gstin: Gstin("24"));
        var far = await CustomerAsync(admin, "Far Traders", gstin: Gstin("27"));

        // The last word of the item and the "Batch" after the line break are together longer than one breakable word.
        await Factory.ExecuteAsOwnerAsync($"update products set name = 'Festival Assortmentofsweets2026' where id = '{goods.ProductId}'");

        var intra = await InvoicedAsync(admin, With(
            With(Bill(Line(goods.ProductId, 3, rate: 33.33m)), "customerId", IdOf(local)), "charges", new[] { new { label = "Packing", amount = 10, igstRate = 18 } }));
        var text = await TextAsync(admin, IdOf(intra));
        var number = intra.GetProperty("number").GetString()!;
        foreach (var part in new[]
        {
            "Tax Invoice", "Original for recipient", number, Gstin("24"), "HSN", intra.GetProperty("lines")[0].GetProperty("hsnCode").GetString()!,
            "Assortmentofsweets2026", "Batch B1", "31 Dec 2030", "Place of supply: Gujarat (24)", "Invoice type: B2B", "CGST", "SGST", "12%", "18%", "Packing", "Round-off",
            intra.GetProperty("amountInWords").GetString()!, "Authorised signatory",
        })
        {
            Assert.Contains(part, text, StringComparison.Ordinal);
        }

        Assert.Contains($"GSTIN: {intra.GetProperty("seller").GetProperty("gstin").GetString()}", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Cancelled", text, StringComparison.Ordinal);

        var inter = await InvoicedAsync(admin, With(Bill(Line(goods.ProductId, 1)), "customerId", IdOf(far)));
        text = await TextAsync(admin, IdOf(inter));
        Assert.Contains("IGST", text, StringComparison.Ordinal);
        Assert.Contains("Place of supply: Maharashtra (27)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("CGST", text, StringComparison.Ordinal);

        var walkIn = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1)));
        Assert.Contains("Invoice type: B2C", await TextAsync(admin, IdOf(walkIn)), StringComparison.Ordinal);

        await ExpectAsync(
            SendWithKeyAsync(admin, $"{Invoices}/{IdOf(walkIn)}/cancel", new { reason = "Wrong item", version = walkIn.GetProperty("version").GetInt64() }, Guid.NewGuid()),
            HttpStatusCode.OK);
        Assert.Contains("Tax Invoice – Cancelled", await TextAsync(admin, IdOf(walkIn)), StringComparison.Ordinal);

        using var file = await admin.GetAsync($"{Invoices}/{IdOf(intra)}/pdf?format=a4");
        Assert.Equal("attachment", file.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal(number.Replace('/', '-') + ".pdf", file.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.True(file.Headers.CacheControl?.NoStore);
        using var pdf = PdfDocument.Open(await file.Content.ReadAsByteArrayAsync());
        Assert.Equal(595, Math.Round(pdf.GetPage(1).Width));

        using var badFormat = await admin.GetAsync($"{Invoices}/{IdOf(intra)}/pdf?format=a5");
        await AssertProblemAsync(badFormat, 400, "validation-failed");
        await ExpectProblemAsync((await AsAsync(ChitraId)).GetAsync($"{Invoices}/{IdOf(intra)}/pdf"), 404, "not-found");
    }

    [Fact]
    [Trait("Scenario", "BE-T-206")]
    public async Task TheThermalRoll_Is80MmWide_AndGrowsWithItsContent()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "PDF-2", Held("B1", 500));
        var name = string.Join(' ', Enumerable.Repeat("Sample", 28))[..189] + " Lastword";
        await Factory.ExecuteAsOwnerAsync($"update products set name = '{name}' where id = '{goods.ProductId}'");

        var one = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1)));
        var many = await InvoicedAsync(admin, Bill([.. Enumerable.Range(0, 40).Select(_ => Line(goods.ProductId, 1))]));

        var shortRoll = await RollAsync(admin, IdOf(one));
        var longRoll = await RollAsync(admin, IdOf(many));

        foreach (var (roll, lines) in new[] { (shortRoll, 1), (longRoll, 40) })
        {
            Assert.InRange(roll.Width, 225.8, 227.8);
            Assert.Equal(lines, roll.Text.Split("Lastword").Length - 1);
            foreach (var part in new[] { "Tax Invoice", "GSTIN", "HSN", "batch B1", "Place of supply", "CGST", "SGST", "Round-off", "Rupees", "Authorised signatory" })
            {
                Assert.Contains(part, roll.Text, StringComparison.Ordinal);
            }
        }

        // The line amount includes tax, so it says so (100.00 at 12% is 112.00).
        Assert.Contains("= 112.00 (incl. GST)", shortRoll.Text, StringComparison.Ordinal);
        Assert.True(longRoll.Height > shortRoll.Height * 4, $"{longRoll.Height} and {shortRoll.Height}");
    }

    [Fact]
    [Trait("Scenario", "BE-T-207")]
    public async Task Branding_Qr_AndBank_ArePrintedOnlyWhenTheyAreSet()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "PDF-3", Held("B1", 50));
        // A bill on credit: the QR asks for what is still outstanding (a paid cash bill has none).
        var invoice = await InvoicedAsync(admin, CreditBill(IdOf(await CustomerAsync(admin)), Line(goods.ProductId, 2)));
        var id = IdOf(invoice);

        await SetLogoAsync(admin, Picture(120, 60));

        var current = await ExpectAsync(admin.GetAsync(Settings), HttpStatusCode.OK);
        Assert.True(current.GetProperty("printBankOnInvoice").GetBoolean());
        await ExpectProblemAsync(admin.PatchAsJsonAsync(Settings, new { version = current.GetProperty("version").GetInt64(), upiId = "shop@ok bank" }), 400, "validation-failed");
        var saved = await ExpectAsync(
            admin.PatchAsJsonAsync(Settings, new
            {
                version = current.GetProperty("version").GetInt64(),
                invoiceTerms = "Goods once sold are not taken back.\nSubject to Surat jurisdiction.",
                upiId = "shop@okbank",
                bankName = "Sample Bank",
                ifsc = "ABCD0123456",
                accountHolder = "Alpha",
                bankAccountNumber = AccountNumber,
            }),
            HttpStatusCode.OK);

        var page = await PageAsync(admin, id);
        Assert.Contains("Goods once sold are not taken back.", page.Text, StringComparison.Ordinal);
        Assert.Contains("Subject to Surat jurisdiction.", page.Text, StringComparison.Ordinal);
        Assert.Contains($"Account number: {AccountNumber}", page.Text, StringComparison.Ordinal);
        Assert.Contains("Scan to pay by UPI", page.Text, StringComparison.Ordinal);
        // The logo and the QR code.
        Assert.Equal(2, page.Codes.Count);
        var uri = Assert.Single(page.Codes.OfType<string>());
        Assert.StartsWith("upi://pay?pa=shop%40okbank&pn=", uri, StringComparison.Ordinal);
        var due = invoice.GetProperty("grandTotal").GetDecimal().ToString("0.00", CultureInfo.InvariantCulture);
        Assert.EndsWith($"&am={due}&cu=INR&tn={Uri.EscapeDataString(invoice.GetProperty("number").GetString()!)}", uri, StringComparison.Ordinal);
        Assert.Equal("1", await ScalarAsync("select count(*)::text from audit_log where changes::text like '%invoice-pdf%'"));
        Assert.DoesNotContain(Factory.Logs.Entries, e => e.Contains(AccountNumber, StringComparison.Ordinal));

        // The buyer, not signed in, gets the same branding and bank details, and the use of the number is recorded.
        var link = await ExpectAsync(admin.PostAsJsonAsync($"{Invoices}/{id}/share-links", new { channel = "link" }), HttpStatusCode.Created);
        var shared = await PrintedAsync(Factory.CreateClient(), new Uri(link.GetProperty("url").GetString()!).PathAndQuery);
        Assert.Contains($"Account number: {AccountNumber}", shared.Text, StringComparison.Ordinal);
        // The logo and the QR code.
        Assert.Equal(2, shared.Codes.Count);
        Assert.Equal(
            "1",
            await ScalarAsync("select count(*)::text from audit_log where changes::text like '%invoice-pdf%' and actor_user_id is null"));

        var changed = await ExpectAsync(
            admin.PatchAsJsonAsync(Settings, new { version = saved.GetProperty("version").GetInt64(), upiId = (string?)null, printBankOnInvoice = false }),
            HttpStatusCode.OK);
        page = await PageAsync(admin, id);
        Assert.DoesNotContain("Bank details", page.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Scan to pay", page.Text, StringComparison.Ordinal);
        Assert.Empty(page.Codes.OfType<string>());
        Assert.Equal("2", await ScalarAsync("select count(*)::text from audit_log where changes::text like '%invoice-pdf%'"));

        await ExpectAsync(admin.PatchAsJsonAsync(Settings, new { version = changed.GetProperty("version").GetInt64(), upiId = "shop@okbank" }), HttpStatusCode.OK);
        await ExpectAsync(
            SendWithKeyAsync(admin, $"{Invoices}/{id}/cancel", new { reason = "Wrong item", version = invoice.GetProperty("version").GetInt64() }, Guid.NewGuid()),
            HttpStatusCode.OK);
        Assert.Empty((await PageAsync(admin, id)).Codes.OfType<string>());
    }

    [Theory]
    [Trait("Scenario", "BE-T-207")]
    [InlineData(600, 100)]
    [InlineData(100, 600)]
    public async Task AWideOrTallLogo_StaysOnThePage_InItsOwnShape(int width, int height)
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "PDF-6", Held("B1", 50));
        var invoice = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1)));
        await SetLogoAsync(admin, Picture(width, height));

        foreach (var format in new[] { "a4", "thermal" })
        {
            using var response = await admin.GetAsync($"{Invoices}/{IdOf(invoice)}/pdf?format={format}");
            using var pdf = PdfDocument.Open(await response.Content.ReadAsByteArrayAsync());
            var page = pdf.GetPage(1);
            // No UPI ID: the logo is the only picture.
            var logo = Assert.Single(page.GetImages()).BoundingBox;
            Assert.True(logo.Left >= 0 && logo.Right <= page.Width && logo.Bottom >= 0 && logo.Top <= page.Height, $"{format}: {logo}");
            Assert.InRange(logo.Width / logo.Height / ((double)width / height), 0.98, 1.02);
        }
    }

    [Fact]
    [Trait("Scenario", "BE-T-208")]
    public async Task AShareLink_OpensTheOnePdf_UntilItExpiresOrIsRevoked()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "PDF-4", Held("B1", 50));
        var customer = await ExpectAsync(
            admin.PostAsJsonAsync(Customers, new { name = "Link Buyer", stateCode = "24", mobile = "9876543210" }), HttpStatusCode.Created);
        var invoice = await InvoicedAsync(admin, With(Bill(Line(goods.ProductId, 1)), "customerId", IdOf(customer)));
        var links = $"{Invoices}/{IdOf(invoice)}/share-links";

        var key = Guid.NewGuid();
        var first = await ExpectAsync(SendWithKeyAsync(admin, links, new { channel = "whatsapp" }, key), HttpStatusCode.Created);
        var created = await ExpectAsync(SendWithKeyAsync(admin, links, new { channel = "whatsapp" }, key), HttpStatusCode.Created);
        Assert.Equal(IdOf(first), IdOf(created));
        Assert.Equal("1", await ScalarAsync("select count(*)::text from invoice_share_links"));

        // The key belongs to one request: another lifetime or recipient is refused.
        await ExpectProblemAsync(SendWithKeyAsync(admin, links, new { channel = "whatsapp", expiresInDays = 5 }, key), 422, "idempotency-key-reused");
        await ExpectProblemAsync(SendWithKeyAsync(admin, links, new { channel = "whatsapp", mobile = "9123456780" }, key), 422, "idempotency-key-reused");

        var url = new Uri(created.GetProperty("url").GetString()!);
        Assert.StartsWith("https://api.test/v1/shared/invoices/", url.AbsoluteUri, StringComparison.Ordinal);
        var token = url.Segments[^1];
        Assert.Equal(43, token.Length);
        var message = created.GetProperty("message").GetString()!;
        Assert.InRange(message.Length, 1, 300);
        Assert.Contains(url.AbsoluteUri, message, StringComparison.Ordinal);
        Assert.StartsWith("https://wa.me/919876543210?text=", created.GetProperty("whatsappUrl").GetString(), StringComparison.Ordinal);
        Assert.StartsWith("sms:+919876543210?body=", created.GetProperty("smsUri").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain("9876543210", created.GetProperty("recipient").GetString(), StringComparison.Ordinal);

        // Only the hash is stored, anywhere.
        Assert.Equal(
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token))),
            await ScalarAsync("select encode(token_hash, 'hex') from invoice_share_links"));
        Assert.Equal("0", await ScalarAsync($"select count(*)::text from audit_log where changes::text like '%{token}%'"));
        Assert.Equal("0", await ScalarAsync($"select count(*)::text from idempotency_keys where response_body::text like '%{token}%'"));

        var anonymous = Factory.CreateClient();
        using (var opened = await anonymous.GetAsync(url.PathAndQuery))
        {
            Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
            Assert.Equal("application/pdf", opened.Content.Headers.ContentType?.MediaType);
            Assert.Equal("inline", opened.Content.Headers.ContentDisposition?.DispositionType);
            Assert.True(opened.Headers.CacheControl?.NoStore);
            Assert.Equal("noindex", opened.Headers.GetValues("X-Robots-Tag").Single());
            Assert.Equal("no-referrer", opened.Headers.GetValues("Referrer-Policy").Single());
            using var pdf = PdfDocument.Open(await opened.Content.ReadAsByteArrayAsync());
            Assert.Contains("Link", pdf.GetPage(1).Text, StringComparison.Ordinal);
        }

        var listed = (await GetAsync(admin, links)).GetProperty("items")[0];
        Assert.Equal(1, listed.GetProperty("openCount").GetInt32());
        Assert.False(listed.TryGetProperty("url", out _));
        Assert.DoesNotContain(Factory.Logs.Entries, e => e.Contains(token, StringComparison.Ordinal));

        // The token of the first answer was replaced by the retry; a random one opens nothing either.
        await InvalidAsync(anonymous, new Uri(first.GetProperty("url").GetString()!).PathAndQuery);
        await InvalidAsync(anonymous, "/v1/shared/invoices/" + new string('a', 43));
        await InvalidAsync(anonymous, "/v1/shared/invoices/short");

        // Company B neither makes nor revokes links of this invoice.
        var other = await AsAsync(ChitraId);
        await ExpectProblemAsync(other.PostAsJsonAsync(links, new { channel = "link" }), 404, "not-found");
        await ExpectProblemAsync(other.GetAsync(links), 404, "not-found");
        await ExpectProblemAsync(other.DeleteAsync($"{links}/{IdOf(created)}"), 404, "not-found");

        await Factory.ExecuteAsOwnerAsync($"update companies set status = 'suspended' where id = '{CompanyA}'");
        await InvalidAsync(anonymous, url.PathAndQuery);
        await Factory.ExecuteAsOwnerAsync($"update companies set status = 'active' where id = '{CompanyA}'");

        using (var revoked = await admin.DeleteAsync($"{links}/{IdOf(created)}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        }

        using (var again = await admin.DeleteAsync($"{links}/{IdOf(created)}"))
        {
            Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        }

        await InvalidAsync(anonymous, url.PathAndQuery);
        await ExpectProblemAsync(SendWithKeyAsync(admin, links, new { channel = "whatsapp" }, key), 422, "idempotency-key-reused");

        var second = await ExpectAsync(admin.PostAsJsonAsync(links, new { channel = "link" }), HttpStatusCode.Created);
        var secondPath = new Uri(second.GetProperty("url").GetString()!).PathAndQuery;
        await ExpectProblemAsync(admin.PostAsJsonAsync(links, new { channel = "link", expiresInDays = 31 }), 400, "validation-failed");
        Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddDays(31);
        await InvalidAsync(anonymous, secondPath);
    }

    [Fact]
    [Trait("Scenario", "BE-T-208")]
    public async Task TheSharedRoute_AllowsThirtyRequestsAMinutePerAddress()
    {
        var anonymous = Factory.CreateClient();
        for (var i = 0; i < 30; i++)
        {
            await InvalidAsync(anonymous, "/v1/shared/invoices/" + new string('b', 43));
        }

        using var refused = await anonymous.GetAsync("/v1/shared/invoices/" + new string('b', 43));
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.True(refused.Headers.CacheControl?.NoStore);
    }

    [Fact]
    [Trait("Scenario", "BE-T-209")]
    public async Task TheInvoiceEmail_CarriesTheLink_AndKeepsItsLimitsAndPermissions()
    {
        var admin = await AsAsync(AshaId);
        var goods = await GoodsAsync(admin, "PDF-5", Held("B1", 50));
        var customer = await ExpectAsync(
            admin.PostAsJsonAsync(Customers, new { name = "Mail Buyer", stateCode = "24", email = "buyer@example.test" }), HttpStatusCode.Created);
        var invoice = await InvoicedAsync(admin, With(Bill(Line(goods.ProductId, 1)), "customerId", IdOf(customer)));
        var number = invoice.GetProperty("number").GetString();
        var email = $"{Invoices}/{IdOf(invoice)}/email";
        var profile = await ExpectAsync(admin.GetAsync(Profile), HttpStatusCode.OK);
        var company = profile.GetProperty("name").GetString();
        var before = Factory.Emails.Sent.Count;

        var key = Guid.NewGuid();
        var result = await ExpectAsync(SendWithKeyAsync(admin, email, new { }, key), HttpStatusCode.Accepted);
        await ExpectAsync(SendWithKeyAsync(admin, email, new { }, key), HttpStatusCode.Accepted);

        Assert.True(result.GetProperty("sent").GetBoolean());
        Assert.Equal("email", result.GetProperty("shareLink").GetProperty("channel").GetString());
        Assert.False(result.GetProperty("shareLink").TryGetProperty("url", out _));
        Assert.Equal("1", await ScalarAsync("select count(*)::text from invoice_share_links"));
        var message = Assert.Single(Factory.Emails.Sent.Skip(before));
        Assert.Equal(("buyer@example.test", EmailTemplate.InvoiceShare), (message.To, message.Template));
        Assert.Equal($"Invoice {number} from {company}", message.Subject);
        Assert.Equal(company, message.SenderName);
        Assert.Equal(profile.GetProperty("contactEmail").GetString(), message.ReplyTo);
        Assert.Contains(message.Link.AbsoluteUri, message.Text, StringComparison.Ordinal);
        using (var opened = await Factory.CreateClient().GetAsync(message.Link.PathAndQuery))
        {
            Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
        }

        var walkIn = await InvoicedAsync(admin, Bill(Line(goods.ProductId, 1)));
        await ExpectProblemAsync(SendWithKeyAsync(admin, $"{Invoices}/{IdOf(walkIn)}/email", new { }, Guid.NewGuid()), 400, "validation-failed");
        await ExpectProblemAsync(SendWithKeyAsync(admin, email, new { to = "not an address" }, Guid.NewGuid()), 400, "validation-failed");
        await ExpectProblemAsync(admin.PostAsJsonAsync(email, new { }), 400, "validation-failed");

        var viewer = await StaffWithAsync("sales_invoices:view");
        await ExpectProblemAsync(SendWithKeyAsync(viewer, email, new { }, Guid.NewGuid()), 403, "forbidden");
        await ExpectProblemAsync(viewer.PostAsJsonAsync($"{Invoices}/{IdOf(invoice)}/share-links", new { channel = "link" }), 403, "forbidden");

        // The buyer is greeted by name only at the buyer's own address, and a stored name stays on one line.
        Assert.Equal("Mail Buyer", message.RecipientName);
        await Factory.ExecuteAsOwnerAsync($"update sales_invoices set buyer_name = E'Mail\\r\\nBcc: x@example.test' where id = '{IdOf(invoice)}'");
        await ExpectAsync(SendWithKeyAsync(admin, email, new { to = "BUYER@example.test" }, Guid.NewGuid()), HttpStatusCode.Accepted);
        Assert.Equal("Mail  Bcc: x@example.test", Factory.Emails.Sent[^1].RecipientName);
        await ExpectAsync(SendWithKeyAsync(admin, email, new { to = "accounts@example.test" }, Guid.NewGuid()), HttpStatusCode.Accepted);
        Assert.Equal(string.Empty, Factory.Emails.Sent[^1].RecipientName);

        await using (var broken = Factory.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IEmailSender, ThrowingSender>())))
        {
            var client = broken.CreateClient();
            client.DefaultRequestHeaders.Authorization = admin.DefaultRequestHeaders.Authorization;
            foreach (var header in admin.DefaultRequestHeaders.Where(h => h.Key != "Authorization"))
            {
                client.DefaultRequestHeaders.TryAddWithoutValidation(header.Key, header.Value);
            }

            var failed = await ExpectAsync(SendWithKeyAsync(client, email, new { to = "other@example.test" }, Guid.NewGuid()), HttpStatusCode.Accepted);
            Assert.False(failed.GetProperty("sent").GetBoolean());
        }

        // 200 invoice emails in a day; the four above are already counted.
        await Factory.ExecuteAsOwnerAsync(
            $"""
            insert into invoice_share_links (id, company_id, sales_invoice_id, token_hash, channel, expires_at, open_count, created_at, updated_at)
            select gen_random_uuid(), company_id, sales_invoice_id, sha256(n::text::bytea), 'email', expires_at, 0, created_at, updated_at
            from invoice_share_links, generate_series(1, 196) n where id = (select id from invoice_share_links order by created_at limit 1)
            """);
        using var limited = await SendWithKeyAsync(admin, email, new { }, Guid.NewGuid());
        await AssertProblemAsync(limited, 429, "email-limit-reached");
    }

    [Fact]
    [Trait("Scenario", "BE-T-208")]
    public async Task OutsideDevelopment_AnHttpShareAddress_StopsTheStart()
    {
        await using var factory = new ApiFactory("Host=127.0.0.1;Port=1;Database=none;Username=none", "Production", withTestModel: false);
        factory.Settings["Share:PublicBaseUrl"] = "http://api.test";

        var refusal = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("https URL outside Development", refusal.Message, StringComparison.Ordinal);
    }

    private sealed class ThrowingSender : IEmailSender
    {
        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken) => throw new InvalidOperationException("mail server down");
    }

    private static async Task SetLogoAsync(HttpClient admin, byte[] picture)
    {
        using var form = Upload(picture, "logo.png", "company-logo");
        var logo = (await ExpectAsync(admin.PostAsync("/v1/files", form), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        var profile = await ExpectAsync(admin.GetAsync(Profile), HttpStatusCode.OK);
        await ExpectAsync(admin.PatchAsJsonAsync(Profile, new { version = profile.GetProperty("version").GetInt64(), logoFileId = logo }), HttpStatusCode.OK);
    }

    /// <summary>A real picture: the other tests' PNG is a signature only.</summary>
    private static byte[] Picture(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.DarkGreen);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    private static async Task InvalidAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        await AssertProblemAsync(response, 404, "share-link-invalid");
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    private sealed record Printed(string Text, double Width, double Height, IReadOnlyList<object> Codes);

    /// <summary>The words of all pages and, for every picture, the text of its code (or a placeholder for a picture without one).</summary>
    private static Task<Printed> PageAsync(HttpClient client, Guid invoiceId, string format = "a4") =>
        PrintedAsync(client, $"{Invoices}/{invoiceId}/pdf?format={format}");

    private static async Task<Printed> PrintedAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var pdf = PdfDocument.Open(await response.Content.ReadAsByteArrayAsync());
        var pages = pdf.GetPages().ToList();
        var text = string.Join(' ', pages.SelectMany(p => p.GetWords()).Select(w => w.Text));
        return new Printed(text, pages[0].Width, pages[0].Height, [.. pages.SelectMany(p => p.GetImages()).Select(Decode)]);
    }

    private static object Decode(IPdfImage image)
    {
        if (!image.TryGetPng(out var png))
        {
            return 0;
        }

        using var bitmap = SKBitmap.Decode(png);
        var grey = bitmap.Pixels.Select(p => p.Red).ToArray();
        var source = new RGBLuminanceSource(grey, bitmap.Width, bitmap.Height, RGBLuminanceSource.BitmapFormat.Gray8);
        return (object?)new MultiFormatReader().decode(new BinaryBitmap(new HybridBinarizer(source)))?.Text ?? 0;
    }

    private static async Task<string> TextAsync(HttpClient client, Guid invoiceId) => (await PageAsync(client, invoiceId)).Text;

    private static Task<Printed> RollAsync(HttpClient client, Guid invoiceId) => PageAsync(client, invoiceId, "thermal");
}
