using System.Globalization;

using Kalgee.Application.Billing;
using Kalgee.Domain.Billing;
using Kalgee.Domain.Tax;

using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

using PdfSharp.Fonts;

namespace Kalgee.Infrastructure.Pdf;

/// <summary>
/// The subscription tax invoice as a PDF, drawn with MigraDoc/PDFsharp (MIT) in the embedded Roboto font (TS-010 step 5, OQ-16).
/// The layout and wording still need the CA's confirmation (listing 4.21).
/// </summary>
public sealed class InvoicePdfRenderer : IInvoicePdfRenderer
{
    static InvoicePdfRenderer()
    {
        // PDFsharp has one resolver per process.
        GlobalFontSettings.FontResolver = new EmbeddedFontResolver();
    }

    public byte[] Render(SubscriptionInvoice invoice)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        var document = new Document();
        document.Info.Title = "Tax invoice " + invoice.Number;
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = EmbeddedFontResolver.Family;
        normal.Font.Size = 10;
        var section = document.AddSection();

        var title = section.AddParagraph("Tax Invoice");
        title.Format.Font.Size = 16;
        title.Format.Font.Bold = true;
        title.Format.SpaceAfter = Unit.FromPoint(12);

        Party(section, "Supplier", invoice.Supplier);
        Party(section, "Billed to", invoice.Recipient);
        var state = GstStates.All.FirstOrDefault(s => s.Code == invoice.PlaceOfSupply)?.Name;
        Block(
            section,
            $"Invoice number: {invoice.Number}",
            $"Invoice date: {Date(invoice.IssueDate)}",
            $"Place of supply: {invoice.PlaceOfSupply} {state}",
            $"SAC: {invoice.Sac}",
            $"Description: Software subscription, {Date(invoice.PeriodStart)} to {Date(invoice.PeriodEnd)}");

        var table = section.AddTable();
        table.Borders.Width = 0.5;
        table.AddColumn(Unit.FromCentimeter(10));
        table.AddColumn(Unit.FromCentimeter(5)).Format.Alignment = ParagraphAlignment.Right;
        Row(table, "Particulars", "Amount (INR)", bold: true);
        Row(table, "Taxable value", Amount(invoice.TaxableValue));
        // CGST with SGST within one state, otherwise IGST.
        if (invoice.Supplier.Gstin[..2] == invoice.PlaceOfSupply)
        {
            Row(table, $"CGST at {Rate(invoice.TaxRate / 2)}%", Amount(invoice.Cgst));
            Row(table, $"SGST at {Rate(invoice.TaxRate / 2)}%", Amount(invoice.Sgst));
        }
        else
        {
            Row(table, $"IGST at {Rate(invoice.TaxRate)}%", Amount(invoice.Igst));
        }

        Row(table, "Total", Amount(invoice.Total), bold: true);

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }

    private static void Party(Section section, string heading, InvoiceParty party)
    {
        var label = section.AddParagraph(heading);
        label.Format.Font.Bold = true;
        Block(section, party.Name, party.Address, $"GSTIN: {party.Gstin}");
    }

    /// <summary>Lines of text, each added as plain text, and a gap after the last one.</summary>
    private static void Block(Section section, params string[] lines)
    {
        foreach (var line in lines)
        {
            section.AddParagraph(line);
        }

        section.LastParagraph!.Format.SpaceAfter = Unit.FromPoint(10);
    }

    private static void Row(Table table, string label, string value, bool bold = false)
    {
        var row = table.AddRow();
        row.Format.Font.Bold = bold;
        row.Cells[0].AddParagraph(label);
        row.Cells[1].AddParagraph(value);
    }

    private static string Amount(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Rate(decimal value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Date(DateOnly date) => date.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>Every font name is answered with Roboto, so nothing depends on the fonts of the server.</summary>
    private sealed class EmbeddedFontResolver : IFontResolver
    {
        public const string Family = "Roboto";

        public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic) =>
            new(bold ? "Roboto-Bold" : "Roboto-Regular", false, italic);

        public byte[] GetFont(string faceName)
        {
            using var resource = typeof(InvoicePdfRenderer).Assembly.GetManifestResourceStream($"Kalgee.Infrastructure.Pdf.Fonts.{faceName}.ttf")
                ?? throw new InvalidOperationException($"The embedded font {faceName} is missing.");
            using var copy = new MemoryStream();
            resource.CopyTo(copy);
            return copy.ToArray();
        }
    }
}
