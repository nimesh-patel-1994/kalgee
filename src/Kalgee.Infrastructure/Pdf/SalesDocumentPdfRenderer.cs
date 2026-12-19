using System.Globalization;

using Kalgee.Application.Sales;
using Kalgee.Domain.CompanySetup;
using Kalgee.Domain.Sales;
using Kalgee.Domain.Tax;

using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

using SkiaSharp;

namespace Kalgee.Infrastructure.Pdf;

/// <summary>
/// The GST sales invoice as an A4 PDF or an 80 mm roll, drawn with MigraDoc/PDFsharp in the embedded Roboto font (TS-031 steps 2
/// to 5). Every text is added as plain text; the only pictures are the logo and the QR code. The layout still needs the CA's
/// confirmation (REQ-NFR-007).
/// </summary>
public sealed class SalesDocumentPdfRenderer : ISalesDocumentRenderer
{
    private const double RollWidthMm = 80;
    private const double RollMarginMm = 4;
    private const double RollTextMm = RollWidthMm - (2 * RollMarginMm);

    /// <summary>The page the roll is first laid out on to measure it; the longest page a PDF reader accepts is 5,080 mm.</summary>
    private const double MeasureHeightMm = 5000;

    private const int LogoPixels = 600;

    /// <param name="Aspect">Width divided by height.</param>
    private sealed record LogoPicture(string Source, double Aspect);

    static SalesDocumentPdfRenderer() => EmbeddedFontResolver.Register();

    public byte[] Render(SalesDocumentModel model, InvoiceTemplate format)
    {
        ArgumentNullException.ThrowIfNull(model);
        return Layout(model.Logo, format, logo => A4(model, logo), (logo, height) => Roll(model, logo, height));
    }

    public byte[] RenderChallan(ChallanDocumentModel model, InvoiceTemplate format)
    {
        ArgumentNullException.ThrowIfNull(model);
        return Layout(model.Logo, format, logo => ChallanA4(model, logo), (logo, height) => ChallanRoll(model, logo, height));
    }

    private static byte[] Layout(byte[]? logoBytes, InvoiceTemplate format, Func<LogoPicture?, Document> a4, Func<LogoPicture?, double, Document> roll)
    {
        var logo = Picture(logoBytes);
        if (format != InvoiceTemplate.Thermal)
        {
            return Save(Draw(a4(logo)));
        }

        // A roll is as long as its content: laid out once on a very long page, then again at the height it used.
        var measured = Draw(roll(logo, MeasureHeightMm));
        if (measured.DocumentRenderer!.FormattedDocument!.PageCount > 1)
        {
            return Save(measured);
        }

        var bottom = measured.DocumentRenderer.GetRenderInfoFromPage(1)!
            .Max(info => info.LayoutInfo.ContentArea.Y!.Point + info.LayoutInfo.ContentArea.Height!.Point);
        return Save(Draw(roll(logo, Unit.FromPoint(bottom).Millimeter + RollMarginMm + 2)));
    }

    private static PdfDocumentRenderer Draw(Document document)
    {
        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        return renderer;
    }

    private static byte[] Save(PdfDocumentRenderer renderer)
    {
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }

    private static Document NewDocument(string title, double fontSize)
    {
        var document = new Document();
        document.Info.Title = title;
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = EmbeddedFontResolver.Family;
        normal.Font.Size = fontSize;
        return document;
    }

    private static Document A4(SalesDocumentModel model, LogoPicture? logo)
    {
        var invoice = model.Invoice;
        var inter = invoice.SupplyType == SupplyType.InterState;
        var document = NewDocument(DocumentTitle(model), 8.5);
        var section = document.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.LeftMargin = Unit.FromCentimeter(1.2);
        section.PageSetup.RightMargin = Unit.FromCentimeter(1.2);
        section.PageSetup.TopMargin = Unit.FromCentimeter(1.2);
        section.PageSetup.BottomMargin = Unit.FromCentimeter(1.2);

        Logo(section.AddParagraph(), logo, 80, 40);
        var title = section.AddParagraph(Title(model));
        title.Format.Font.Size = 15;
        title.Format.Font.Bold = true;
        section.AddParagraph("Original for recipient").Format.SpaceAfter = Unit.FromPoint(6);

        var head = section.AddTable();
        head.AddColumn(Unit.FromCentimeter(9.3));
        head.AddColumn(Unit.FromCentimeter(9.3));
        var row = head.AddRow();
        Fill(row.Cells[0].Elements, Seller(model));
        Fill(row.Cells[1].Elements, Heading(model));
        row = head.AddRow();
        row.TopPadding = Unit.FromPoint(6);
        Fill(row.Cells[0].Elements, Party("Billed to", invoice.Buyer));
        if (invoice.ShipTo is { } shipTo)
        {
            Fill(row.Cells[1].Elements, Party("Shipped to", shipTo));
        }

        Gap(section);
        var lines = Grid(section, 0.6, 4.4, 1.4, 1.5, 1.5, 1.3, 1.7, 1.4, 2.8, 2.0);
        Row(lines, true, 2, "#", "Item", "HSN", "Qty", "Rate", "Disc.", "Taxable", "GST %", inter ? "IGST" : "CGST + SGST", "Amount");
        lines.Rows[0].HeadingFormat = true;
        var no = 0;
        foreach (var line in invoice.Lines)
        {
            Row(
                lines,
                false,
                2,
                (++no).ToString(CultureInfo.InvariantCulture),
                $"{line.ItemName}\nBatch {line.BatchNumber}, exp. {Date(line.ExpiryDate)}",
                line.HsnCode,
                $"{Number(line.Quantity)} {line.UnitCode}",
                Amount(line.Rate),
                Amount(line.Discount),
                Amount(line.Taxable),
                TaxLabel(line.TaxType, line.Tax.IgstRate + line.Tax.CgstRate + line.Tax.SgstRate),
                TaxAmounts(inter, line.Tax.IgstAmount, line.Tax.CgstAmount, line.Tax.SgstAmount),
                Amount(line.LineTotal));
        }

        foreach (var charge in invoice.Charges)
        {
            Row(
                lines,
                false,
                2,
                string.Empty,
                charge.Label,
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty,
                Amount(charge.Amount),
                TaxLabel(TaxType.Taxable, charge.Tax.IgstRate + charge.Tax.CgstRate + charge.Tax.SgstRate),
                TaxAmounts(inter, charge.Tax.IgstAmount, charge.Tax.CgstAmount, charge.Tax.SgstAmount),
                Amount(charge.Amount + charge.Tax.IgstAmount + charge.Tax.CgstAmount + charge.Tax.SgstAmount));
        }

        Gap(section);
        var summary = Grid(section, 3, 3, 3, 3);
        Row(summary, true, 1, "GST rate", "Taxable value", inter ? "IGST" : "CGST", inter ? "Total tax" : "SGST");
        foreach (var rate in Summary(invoice))
        {
            Row(summary, false, 1, rate.Label, Amount(rate.Taxable), Amount(inter ? rate.Igst : rate.Cgst), Amount(inter ? rate.Igst : rate.Sgst));
        }

        Gap(section);
        var totals = Grid(section, 6, 3);
        foreach (var (label, value) in Totals(invoice))
        {
            Row(totals, false, 1, label, value);
        }

        totals.Rows[totals.Rows.Count - 1].Format.Font.Bold = true;
        Fill(section, Closing(model), model.UpiQr, 30);
        return document;
    }

    private static Document Roll(SalesDocumentModel model, LogoPicture? logo, double heightMm)
    {
        var invoice = model.Invoice;
        var inter = invoice.SupplyType == SupplyType.InterState;
        var document = NewDocument(DocumentTitle(model), 7.5);
        var section = document.AddSection();
        section.PageSetup.PageWidth = Unit.FromMillimeter(RollWidthMm);
        section.PageSetup.PageHeight = Unit.FromMillimeter(heightMm);
        section.PageSetup.LeftMargin = Unit.FromMillimeter(RollMarginMm);
        section.PageSetup.RightMargin = Unit.FromMillimeter(RollMarginMm);
        section.PageSetup.TopMargin = Unit.FromMillimeter(RollMarginMm);
        section.PageSetup.BottomMargin = Unit.FromMillimeter(RollMarginMm);

        Logo(section.AddParagraph(), logo, RollTextMm, 20);
        var title = section.AddParagraph(Title(model));
        title.Format.Font.Size = 10;
        title.Format.Font.Bold = true;
        section.AddParagraph("Original for recipient");
        Fill(section, Seller(model));
        Rule(section);
        Fill(section, Heading(model));
        Rule(section);
        Fill(section, Party("Billed to", invoice.Buyer));
        if (invoice.ShipTo is { } shipTo)
        {
            Fill(section, Party("Shipped to", shipTo));
        }

        Rule(section);
        var no = 0;
        foreach (var line in invoice.Lines)
        {
            var rate = line.Tax.IgstRate + line.Tax.CgstRate + line.Tax.SgstRate;
            Fill(
                section,
                [
                    $"{(++no).ToString(CultureInfo.InvariantCulture)}. {line.ItemName}",
                    $"HSN {line.HsnCode}, batch {line.BatchNumber}, exp. {Date(line.ExpiryDate)}",
                    $"{Number(line.Quantity)} {line.UnitCode} x {Amount(line.Rate)}"
                        + (line.Discount > 0 ? $" - {Amount(line.Discount)}" : string.Empty) + $" = {Amount(line.LineTotal)} (incl. GST)",
                    $"Taxable {Amount(line.Taxable)}, GST {TaxLabel(line.TaxType, rate)}: "
                        + RollTax(inter, line.Tax.IgstAmount, line.Tax.CgstAmount, line.Tax.SgstAmount),
                ]);
        }

        foreach (var charge in invoice.Charges)
        {
            var rate = charge.Tax.IgstRate + charge.Tax.CgstRate + charge.Tax.SgstRate;
            Fill(
                section,
                [
                    $"{charge.Label}: {Amount(charge.Amount)}",
                    $"GST {TaxLabel(TaxType.Taxable, rate)}: " + RollTax(inter, charge.Tax.IgstAmount, charge.Tax.CgstAmount, charge.Tax.SgstAmount),
                ]);
        }

        Rule(section);
        foreach (var row in Summary(invoice))
        {
            section.AddParagraph($"{row.Label} on {Amount(row.Taxable)}: " + RollTax(inter, row.Igst, row.Cgst, row.Sgst));
        }

        Rule(section);
        var totals = section.AddTable();
        totals.AddColumn(Unit.FromMillimeter(RollTextMm * 0.6));
        totals.AddColumn(Unit.FromMillimeter(RollTextMm * 0.4));
        foreach (var (label, value) in Totals(invoice))
        {
            Row(totals, false, 1, label, value);
        }

        totals.Rows[totals.Rows.Count - 1].Format.Font.Bold = true;
        Fill(section, Closing(model), model.UpiQr, 32);
        return document;
    }

    private static string Title(SalesDocumentModel model) =>
        model.CreditNote is not null ? "Credit Note"
        : model.Invoice.Status == SalesInvoiceStatus.Cancelled ? "Tax Invoice – Cancelled"
        : "Tax Invoice";

    private static string DocumentTitle(SalesDocumentModel model) => (model.CreditNote is null ? "Tax invoice " : "Credit note ") + model.Invoice.Number;

    private static Document ChallanA4(ChallanDocumentModel model, LogoPicture? logo)
    {
        var challan = model.Challan;
        var document = NewDocument("Delivery challan " + challan.Number, 8.5);
        var section = document.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.LeftMargin = Unit.FromCentimeter(1.2);
        section.PageSetup.RightMargin = Unit.FromCentimeter(1.2);
        section.PageSetup.TopMargin = Unit.FromCentimeter(1.2);
        section.PageSetup.BottomMargin = Unit.FromCentimeter(1.2);

        Logo(section.AddParagraph(), logo, 80, 40);
        var title = section.AddParagraph("Delivery Challan");
        title.Format.Font.Size = 15;
        title.Format.Font.Bold = true;
        section.AddParagraph("Not a tax invoice").Format.SpaceAfter = Unit.FromPoint(6);

        var head = section.AddTable();
        head.AddColumn(Unit.FromCentimeter(9.3));
        head.AddColumn(Unit.FromCentimeter(9.3));
        var row = head.AddRow();
        Fill(row.Cells[0].Elements, ChallanSeller(model));
        Fill(row.Cells[1].Elements, ChallanHeading(challan));
        row = head.AddRow();
        row.TopPadding = Unit.FromPoint(6);
        Fill(row.Cells[0].Elements, Party("Sent to", model.Consignee));

        Gap(section);
        var lines = Grid(section, 0.8, 6.2, 3.4, 2.4, 2.8, 3.0);
        Row(lines, true, 3, "#", "Item", "Batch", "Qty", "Value rate", "Value");
        lines.Rows[0].HeadingFormat = true;
        var no = 0;
        foreach (var line in challan.Lines)
        {
            Row(
                lines,
                false,
                3,
                (++no).ToString(CultureInfo.InvariantCulture),
                line.ItemName,
                $"{line.BatchNumber}, exp. {Date(line.ExpiryDate)}",
                $"{Number(line.Quantity)} {line.UnitCode}",
                Amount(line.Rate),
                Amount(SalesTotals.Gross(line.Quantity, line.Rate)));
        }

        Gap(section);
        var totals = Grid(section, 6, 3);
        Row(totals, false, 1, "Value of goods (INR, for information)", Amount(challan.ValueTotal));
        totals.Rows[totals.Rows.Count - 1].Format.Font.Bold = true;
        Gap(section);
        Fill(section, ChallanClosing(challan));
        var signature = section.AddParagraph("For the seller\n\n\nAuthorised signatory");
        signature.Format.Alignment = ParagraphAlignment.Right;
        signature.Format.SpaceBefore = Unit.FromPoint(8);
        return document;
    }

    private static Document ChallanRoll(ChallanDocumentModel model, LogoPicture? logo, double heightMm)
    {
        var challan = model.Challan;
        var document = NewDocument("Delivery challan " + challan.Number, 7.5);
        var section = document.AddSection();
        section.PageSetup.PageWidth = Unit.FromMillimeter(RollWidthMm);
        section.PageSetup.PageHeight = Unit.FromMillimeter(heightMm);
        section.PageSetup.LeftMargin = Unit.FromMillimeter(RollMarginMm);
        section.PageSetup.RightMargin = Unit.FromMillimeter(RollMarginMm);
        section.PageSetup.TopMargin = Unit.FromMillimeter(RollMarginMm);
        section.PageSetup.BottomMargin = Unit.FromMillimeter(RollMarginMm);

        Logo(section.AddParagraph(), logo, RollTextMm, 20);
        var title = section.AddParagraph("Delivery Challan");
        title.Format.Font.Size = 10;
        title.Format.Font.Bold = true;
        section.AddParagraph("Not a tax invoice");
        Fill(section, ChallanSeller(model));
        Rule(section);
        Fill(section, ChallanHeading(challan));
        Rule(section);
        Fill(section, Party("Sent to", model.Consignee));
        Rule(section);
        var no = 0;
        foreach (var line in challan.Lines)
        {
            Fill(
                section,
                [
                    $"{(++no).ToString(CultureInfo.InvariantCulture)}. {line.ItemName}",
                    $"Batch {line.BatchNumber}, exp. {Date(line.ExpiryDate)}",
                    $"{Number(line.Quantity)} {line.UnitCode} x {Amount(line.Rate)} = {Amount(SalesTotals.Gross(line.Quantity, line.Rate))}",
                ]);
        }

        Rule(section);
        section.AddParagraph($"Value of goods (INR, for information): {Amount(challan.ValueTotal)}").Format.Font.Bold = true;
        Fill(section, ChallanClosing(challan));
        var signature = section.AddParagraph("For the seller\n\n\nAuthorised signatory");
        signature.Format.Alignment = ParagraphAlignment.Right;
        signature.Format.SpaceBefore = Unit.FromPoint(8);
        return document;
    }

    private static List<string> ChallanSeller(ChallanDocumentModel model)
    {
        var lines = Party(null, model.Seller);
        if (model.FssaiLicence is { Length: > 0 } licence)
        {
            lines.Add($"FSSAI licence: {licence}");
        }

        return lines;
    }

    private static List<string> ChallanHeading(DeliveryChallanDto challan) =>
    [
        $"Challan number: {challan.Number}",
        $"Challan date: {Date(challan.ChallanDate)}",
        $"Purpose: {PurposeName(challan.Purpose)}",
    ];

    private static List<string> ChallanClosing(DeliveryChallanDto challan)
    {
        var lines = new List<string> { "Goods sent for the purpose above, not sold. They are invoiced when sold and the rest is returned." };
        if (challan.Notes is { Length: > 0 } notes)
        {
            lines.Add($"Notes: {notes}");
        }

        return lines;
    }

    private static string PurposeName(ChallanPurpose purpose) => purpose switch
    {
        ChallanPurpose.OnApproval => "On approval",
        ChallanPurpose.Exhibition => "Exhibition",
        _ => "Other",
    };

    private static List<string> Seller(SalesDocumentModel model)
    {
        var lines = Party(null, model.Invoice.Seller);
        if (model.FssaiLicence is { Length: > 0 } licence)
        {
            lines.Add($"FSSAI licence: {licence}");
        }

        return lines;
    }

    private static List<string> Heading(SalesDocumentModel model)
    {
        var invoice = model.Invoice;
        if (model.CreditNote is { } note)
        {
            return
            [
                $"Credit note number: {invoice.Number}",
                $"Credit note date: {Date(invoice.InvoiceDate)}",
                $"Against invoice {note.AgainstNumber} dated {Date(note.AgainstDate)}",
                $"Place of supply: {invoice.PlaceOfSupplyStateName} ({invoice.PlaceOfSupplyStateCode})",
                $"Supply: {(invoice.SupplyType == SupplyType.InterState ? "Inter-state (IGST)" : "Within the state (CGST and SGST)")}",
                $"Invoice type: {invoice.InvoiceType.ToString().ToUpperInvariant()}",
                $"Reason: {note.Reason}",
            ];
        }

        var lines = new List<string>
        {
            $"Invoice number: {invoice.Number}",
            $"Invoice date: {Date(invoice.InvoiceDate)}",
            $"Place of supply: {invoice.PlaceOfSupplyStateName} ({invoice.PlaceOfSupplyStateCode})",
            $"Supply: {(invoice.SupplyType == SupplyType.InterState ? "Inter-state (IGST)" : "Within the state (CGST and SGST)")}",
            $"Invoice type: {invoice.InvoiceType.ToString().ToUpperInvariant()}",
            $"Bill type: {BillName(invoice.BillType)}",
        };
        if (invoice.DueDate is { } due)
        {
            lines.Add($"Due date: {Date(due)}");
        }

        return lines;
    }

    private static List<string> Party(string? heading, SalesPartyDto party)
    {
        var lines = new List<string>();
        if (heading is not null)
        {
            lines.Add(heading);
        }

        lines.Add(party.Name);
        if (party.Address is { Length: > 0 } address)
        {
            lines.Add(address);
        }

        if (party.StateCode is { Length: > 0 } code)
        {
            lines.Add($"State: {party.StateName} ({code})");
        }

        if (party.Gstin is { Length: > 0 } gstin)
        {
            lines.Add($"GSTIN: {gstin}");
        }

        if (party.Mobile is { Length: > 0 } mobile)
        {
            lines.Add($"Phone: {mobile}");
        }

        return lines;
    }

    private static IReadOnlyList<RateSummaryRow> Summary(SalesInvoiceDto invoice) => RateSummary.Of(
        invoice.Lines
            .Select(l => new RateSummaryInput(
                l.TaxType, l.Tax.IgstRate + l.Tax.CgstRate + l.Tax.SgstRate, l.Taxable, l.Tax.CgstAmount, l.Tax.SgstAmount, l.Tax.IgstAmount))
            .Concat(invoice.Charges.Select(c => new RateSummaryInput(
                TaxType.Taxable, c.Tax.IgstRate + c.Tax.CgstRate + c.Tax.SgstRate, c.Amount, c.Tax.CgstAmount, c.Tax.SgstAmount, c.Tax.IgstAmount))));

    private static IEnumerable<(string Label, string Value)> Totals(SalesInvoiceDto invoice)
    {
        yield return ("Taxable value of the items", Amount(invoice.TaxableTotal));
        if (invoice.ChargesTotal > 0)
        {
            yield return ("Other charges", Amount(invoice.ChargesTotal));
        }

        if (invoice.SupplyType == SupplyType.InterState)
        {
            yield return ("IGST", Amount(invoice.IgstTotal));
        }
        else
        {
            yield return ("CGST", Amount(invoice.CgstTotal));
            yield return ("SGST", Amount(invoice.SgstTotal));
        }

        yield return ("Round-off", Amount(invoice.RoundOff));
        yield return ("Grand total (INR)", Amount(invoice.GrandTotal));
    }

    /// <summary>What follows the totals; the QR code goes after these lines.</summary>
    private static List<string> Closing(SalesDocumentModel model)
    {
        var invoice = model.Invoice;
        var lines = new List<string> { "Amount in words: " + invoice.AmountInWords };
        if (invoice.Transport is { } transport)
        {
            Add("Transporter", transport.TransporterName);
            Add("Transporter ID", transport.TransporterId);
            Add("Vehicle number", transport.VehicleNumber);
            Add("E-way bill number", transport.EwayBillNumber);
        }

        // Reserved for the e-invoice module (OQ-91): nothing sets these in PH-2.
        if (invoice.EInvoice is { Irn: { } irn } einvoice)
        {
            lines.Add($"IRN: {irn}");
            Add("Acknowledgement number", einvoice.AckNumber);
            Add("Acknowledgement date", einvoice.AckDate is { } ack ? Date(DateOnly.FromDateTime(ack.UtcDateTime)) : null);
        }

        if (model.Terms is { Length: > 0 } terms)
        {
            lines.Add("Terms");
            lines.AddRange(terms.ReplaceLineEndings("\n").Split('\n'));
        }

        if (model.Bank is { } bank)
        {
            lines.Add("Bank details");
            lines.Add(bank.BankName + (bank.Branch is { Length: > 0 } branch ? $", {branch}" : string.Empty));
            Add("Account holder", bank.AccountHolder);
            lines.Add($"Account number: {bank.AccountNumber}");
            Add("IFSC", bank.Ifsc);
        }

        return lines;

        void Add(string label, string? value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                lines.Add($"{label}: {value}");
            }
        }
    }

    private static void Fill(Section section, List<string> closing, byte[]? qr, double qrMm)
    {
        Gap(section);
        Fill(section, closing);
        if (qr is not null)
        {
            var image = section.AddParagraph().AddImage("base64:" + Convert.ToBase64String(qr));
            image.LockAspectRatio = true;
            image.Width = Unit.FromMillimeter(qrMm);
            section.AddParagraph("Scan to pay by UPI");
        }

        var signature = section.AddParagraph($"For the seller\n\n\nAuthorised signatory");
        signature.Format.Alignment = ParagraphAlignment.Right;
        signature.Format.SpaceBefore = Unit.FromPoint(8);
    }

    private static void Fill(Section section, List<string> lines)
    {
        foreach (var line in lines)
        {
            section.AddParagraph(Breakable(line));
        }
    }

    private static void Fill(DocumentElements elements, List<string> lines)
    {
        foreach (var line in lines)
        {
            elements.AddParagraph(Breakable(line));
        }
    }

    private static void Gap(Section section) => section.AddParagraph().Format.Font.Size = 4;

    private static void Rule(Section section)
    {
        var rule = section.AddParagraph();
        rule.Format.Borders.Bottom.Width = 0.5;
        rule.Format.Font.Size = 3;
        rule.Format.SpaceAfter = Unit.FromPoint(2);
    }

    private static Table Grid(Section section, params double[] centimetres)
    {
        var table = section.AddTable();
        table.Borders.Width = 0.4;
        table.LeftPadding = Unit.FromPoint(2);
        table.RightPadding = Unit.FromPoint(2);
        foreach (var width in centimetres)
        {
            table.AddColumn(Unit.FromCentimeter(width));
        }

        return table;
    }

    /// <param name="table">The table.</param>
    /// <param name="header">A bold heading row.</param>
    /// <param name="left">How many cells from the start are left-aligned; the rest are numbers, right-aligned.</param>
    /// <param name="cells">The texts.</param>
    private static void Row(Table table, bool header, int left, params string[] cells)
    {
        var row = table.AddRow();
        row.Format.Font.Bold = header;
        for (var i = 0; i < cells.Length; i++)
        {
            var paragraph = row.Cells[i].AddParagraph(Breakable(cells[i]));
            paragraph.Format.Alignment = i < left ? ParagraphAlignment.Left : ParagraphAlignment.Right;
        }
    }

    /// <summary>MigraDoc never breaks inside a word, so a very long one would run off the page: it gets spaces.</summary>
    private static string Breakable(string text) => string.Join('\n', text.Split('\n').Select(BreakableLine));

    private static string BreakableLine(string text)
    {
        const int longest = 24;
        var words = text.Split(' ');
        for (var i = 0; i < words.Length; i++)
        {
            if (words[i].Length > longest)
            {
                words[i] = string.Join(' ', words[i].Chunk(longest).Select(c => new string(c)));
            }
        }

        return string.Join(' ', words);
    }

    /// <summary>As large as fits the box, keeping its shape.</summary>
    private static void Logo(Paragraph paragraph, LogoPicture? logo, double maxWidthMm, double maxHeightMm)
    {
        if (logo is null)
        {
            return;
        }

        var image = paragraph.AddImage(logo.Source);
        image.LockAspectRatio = true;
        // One side only is set; the other follows from the shape.
        if (logo.Aspect > maxWidthMm / maxHeightMm)
        {
            image.Width = Unit.FromMillimeter(maxWidthMm);
        }
        else
        {
            image.Height = Unit.FromMillimeter(maxHeightMm);
        }
    }

    /// <summary>The logo as a PNG no larger than it prints (an upload may be WebP, which the PDF library does not read).</summary>
    private static LogoPicture? Picture(byte[]? content)
    {
        if (content is null)
        {
            return null;
        }

        // An upload is checked by its first bytes only, so a damaged file prints no logo.
        using var data = SKData.CreateCopy(content);
        using SKCodec? codec = SKCodec.Create(data);
#pragma warning disable CA1508 // Create gives null for bytes that are no picture, whatever its annotation says
        using var bitmap = codec is null ? null : SKBitmap.Decode(codec);
#pragma warning restore CA1508
        if (bitmap is null)
        {
            return null;
        }

        var scale = Math.Min(1d, (double)LogoPixels / Math.Max(bitmap.Width, bitmap.Height));
        using var resized = bitmap.Resize(
            new SKImageInfo(Math.Max(1, (int)(bitmap.Width * scale)), Math.Max(1, (int)(bitmap.Height * scale))), SKSamplingOptions.Default);
        using var png = (resized ?? bitmap).Encode(SKEncodedImageFormat.Png, 100);
        return new LogoPicture("base64:" + Convert.ToBase64String(png.ToArray()), (double)bitmap.Width / bitmap.Height);
    }

    private static string TaxLabel(TaxType taxType, decimal rate) => new RateSummaryRow(taxType, rate, 0, 0, 0, 0).Label;

    private static string TaxAmounts(bool inter, decimal igst, decimal cgst, decimal sgst) =>
        inter ? Amount(igst) : $"{Amount(cgst)} + {Amount(sgst)}";

    private static string RollTax(bool inter, decimal igst, decimal cgst, decimal sgst) =>
        inter ? $"IGST {Amount(igst)}" : $"CGST {Amount(cgst)}, SGST {Amount(sgst)}";

    private static string BillName(BillType billType) => billType switch
    {
        BillType.ExhibitionSale => "Exhibition sale",
        BillType.OnlineOrder => "Online order",
        _ => billType.ToString(),
    };

    private static string Amount(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Number(decimal value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Date(DateOnly date) => date.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
}
