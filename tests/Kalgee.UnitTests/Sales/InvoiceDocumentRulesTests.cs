using Kalgee.Domain.Purchasing;
using Kalgee.Domain.Sales;
using Kalgee.Domain.Tax;

namespace Kalgee.UnitTests.Sales;

/// <summary>The words, the tax summary and the share message of a printed invoice (TS-031). Pure, no database.</summary>
[Trait("Scenario", "BE-T-204")]
[Trait("Batch", "WB-2.2.2")]
public sealed class InvoiceDocumentRulesTests
{
    [Theory]
    [InlineData("12345678.50", "Rupees One Crore Twenty Three Lakh Forty Five Thousand Six Hundred Seventy Eight and Fifty Paise Only")]
    [InlineData("100000", "Rupees One Lakh Only")]
    [InlineData("0.99", "Rupees Zero and Ninety Nine Paise Only")]
    public void AnAmount_IsSaidInIndianWords(string amount, string words) =>
        Assert.Equal(words, AmountInWords.Rupees(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void TheSummary_HasOneRowPerRate_AndOneForNilRated()
    {
        var rows = RateSummary.Of(
        [
            new(TaxType.Taxable, 12, 200, 12, 12, 0),
            new(TaxType.Taxable, 5, 100, 2.5m, 2.5m, 0),
            new(TaxType.Taxable, 12, 50, 3, 3, 0),
            new(TaxType.NilRated, 0, 40, 0, 0, 0),
        ]);

        Assert.Equal(["5%", "12%", "Nil-rated"], rows.Select(r => r.Label));
        Assert.Equal((250m, 15m, 15m), (rows[1].Taxable, rows[1].Cgst, rows[1].Sgst));
        Assert.Equal(40m, rows[2].Taxable);
    }

    [Fact]
    public void TheMessage_IsAtMost300Characters_AndKeepsTheWholeLink()
    {
        var url = new Uri("https://api.example.test/v1/shared/invoices/" + new string('a', 43));
        var message = ShareMessage.Build("INV/2627/00001", new DateOnly(2026, 11, 5), new string('N', 250), 1180, url);

        Assert.Equal(ShareMessage.MaxLength, message.Length);
        Assert.EndsWith(url.AbsoluteUri, message, StringComparison.Ordinal);
        Assert.StartsWith("Invoice INV/2627/00001 dated 5 Nov 2026 from NNN", message, StringComparison.Ordinal);
        Assert.Contains("for ₹1180.00.", message, StringComparison.Ordinal);
    }

    [Fact]
    public void AShortMessage_IsNotCut_AndAControlCharacterInTheNameIsDropped()
    {
        var url = new Uri("https://api.example.test/v1/shared/invoices/" + new string('a', 43));
        var message = ShareMessage.Build("INV/2627/00001", new DateOnly(2026, 11, 5), "Alpha\r\n Traders ", 99.5m, url);

        Assert.Equal($"Invoice INV/2627/00001 dated 5 Nov 2026 from Alpha Traders for ₹99.50. View or download: {url.AbsoluteUri}", message);
    }

    [Fact]
    public void TheDeviceTargets_CarryTheNumberAndTheEncodedText()
    {
        Assert.Equal("https://wa.me/919876543210?text=a%20%26%20b", ShareMessage.WhatsappUrl("+919876543210", "a & b").AbsoluteUri);
        Assert.Equal("https://wa.me/?text=hi", ShareMessage.WhatsappUrl(null, "hi").AbsoluteUri);
        Assert.Equal("sms:+919876543210?body=a%20%26%20b", ShareMessage.SmsUri("+919876543210", "a & b"));
    }
}
