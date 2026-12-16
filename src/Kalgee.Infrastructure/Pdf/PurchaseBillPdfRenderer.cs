using System.Globalization;

using Kalgee.Application.Purchasing;
using Kalgee.Domain.Tax;

using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

namespace Kalgee.Infrastructure.Pdf;

/// <summary>
/// The record of an entered purchase bill as an A4 PDF, drawn with MigraDoc/PDFsharp in the embedded Roboto font (TS-028 step 7,
/// SEC-BE-025). Every text is added as plain text; nothing is read from a file or a link. The layout is the shop's own record, not
/// the supplier's tax invoice.
/// </summary>
public sealed class PurchaseBillPdfRenderer : IPurchaseBillPdfRenderer
{
    static PurchaseBillPdfRenderer() => EmbeddedFontResolver.Register();

    public byte[] Render(PurchaseBillPrint print)
    {
        ArgumentNullException.ThrowIfNull(print);
        var bill = print.Bill;
        var inter = bill.SupplyType == SupplyType.InterState;
        var document = new Document();
        document.Info.Title = "Purchase bill " + bill.Number;
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = EmbeddedFontResolver.Family;
        normal.Font.Size = 9;
        var section = document.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.LeftMargin = Unit.FromCentimeter(1.5);
        section.PageSetup.RightMargin = Unit.FromCentimeter(1.5);

        var title = section.AddParagraph("Purchase Bill");
        title.Format.Font.Size = 16;
        title.Format.Font.Bold = true;
        title.Format.SpaceAfter = Unit.FromPoint(8);

        Party(section, "Billed to (our company)", print.Company);
        Party(section, "Supplier", print.Supplier);
        Block(
            section,
            $"Our bill number: {bill.Number}",
            $"Supplier's bill number: {bill.SupplierBillNumber}",
            $"Bill date: {Date(bill.BillDate)}    Due date: {Date(bill.DueDate)}",
            $"Supply: {(inter ? "Inter-state (IGST)" : "Within the state (CGST and SGST)")}" + (bill.GoodsReceiptNumber is { } grn ? $"    Goods receipt: {grn}" : string.Empty));

        var lines = section.AddTable();
        lines.Borders.Width = 0.5;
        foreach (var width in new[] { 0.7, 3.6, 1.7, 1.8, 1.4, 2.0, 4.8, 2.0 })
        {
            lines.AddColumn(Unit.FromCentimeter(width));
        }

        Row(lines, true, "#", "Item (HSN)", "Qty", "Rate", "Discount", "Taxable", inter ? "IGST" : "CGST + SGST", "Amount");
        var no = 0;
        foreach (var line in bill.Lines)
        {
            var tax = line.Tax;
            var taxText = inter
                ? $"{Rate(tax.IgstRate)}%  {Amount(tax.IgstAmount)}"
                : $"{Rate(tax.CgstRate)}%  {Amount(tax.CgstAmount)} + {Rate(tax.SgstRate)}%  {Amount(tax.SgstAmount)}";
            Row(
                lines,
                false,
                (++no).ToString(CultureInfo.InvariantCulture),
                line.ItemName + (line.HsnCode is { Length: > 0 } hsn ? $" ({hsn})" : string.Empty),
                $"{Quantity(line.Quantity)} {line.UnitCode}",
                Amount(line.Rate),
                Amount(line.Discount),
                Amount(line.Taxable),
                taxText,
                Amount(line.Taxable + tax.CgstAmount + tax.SgstAmount + tax.IgstAmount));
        }

        section.AddParagraph().Format.SpaceAfter = Unit.FromPoint(6);
        var totals = section.AddTable();
        totals.Borders.Width = 0.5;
        totals.AddColumn(Unit.FromCentimeter(11)).Format.Alignment = ParagraphAlignment.Left;
        totals.AddColumn(Unit.FromCentimeter(7)).Format.Alignment = ParagraphAlignment.Right;
        Total(totals, "Taxable value of the items", Amount(bill.Subtotal));
        if (bill.Freight > 0)
        {
            Total(totals, $"Freight (GST {Rate(Applied(bill.FreightTax))}%)", Amount(bill.Freight));
        }

        if (bill.OtherCharges > 0)
        {
            Total(totals, $"Other charges (GST {Rate(Applied(bill.OtherChargesTax))}%)", Amount(bill.OtherCharges));
        }

        if (inter)
        {
            Total(totals, "IGST", Amount(bill.IgstTotal));
        }
        else
        {
            Total(totals, "CGST", Amount(bill.CgstTotal));
            Total(totals, "SGST", Amount(bill.SgstTotal));
        }

        Total(totals, "Round-off", Amount(bill.RoundOff));
        Total(totals, "Total", Amount(bill.GrandTotal), bold: true);
        Total(totals, "Paid", Amount(bill.PaidAmount));
        Total(totals, "Debit notes", Amount(bill.DebitNoteTotal));
        Total(totals, "Outstanding", Amount(bill.Outstanding), bold: true);

        var words = section.AddParagraph(print.AmountInWords);
        words.Format.SpaceBefore = Unit.FromPoint(8);
        words.Format.Font.Bold = true;

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }

    private static void Party(Section section, string heading, PrintParty party)
    {
        section.AddParagraph(heading).Format.Font.Bold = true;
        var lines = new List<string> { party.Name };
        if (party.Address.Length > 0)
        {
            lines.Add(party.Address);
        }

        lines.Add($"State: {party.StateName}");
        if (!string.IsNullOrWhiteSpace(party.Gstin))
        {
            lines.Add($"GSTIN: {party.Gstin}");
        }

        Block(section, [.. lines]);
    }

    /// <summary>Lines of text, each added as plain text, and a gap after the last one.</summary>
    private static void Block(Section section, params string[] lines)
    {
        foreach (var line in lines)
        {
            section.AddParagraph(line);
        }

        section.LastParagraph!.Format.SpaceAfter = Unit.FromPoint(8);
    }

    private static void Row(Table table, bool header, params string[] cells)
    {
        var row = table.AddRow();
        row.Format.Font.Bold = header;
        for (var i = 0; i < cells.Length; i++)
        {
            var paragraph = row.Cells[i].AddParagraph(cells[i]);
            paragraph.Format.Alignment = i is 0 or 1 ? ParagraphAlignment.Left : ParagraphAlignment.Right;
        }
    }

    private static void Total(Table table, string label, string value, bool bold = false)
    {
        var row = table.AddRow();
        row.Format.Font.Bold = bold;
        row.Cells[0].AddParagraph(label);
        row.Cells[1].AddParagraph(value);
    }

    /// <summary>The GST rate a charge was taxed at, whichever the supply.</summary>
    private static decimal Applied(LineTaxDto tax) => tax.IgstRate + tax.CgstRate + tax.SgstRate;

    private static string Amount(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Quantity(decimal value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Rate(decimal value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Date(DateOnly date) => date.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
}
