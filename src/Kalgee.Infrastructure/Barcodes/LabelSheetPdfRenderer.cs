using Kalgee.Application.Barcodes;
using Kalgee.Infrastructure.Pdf;

using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;

using PdfSharp.Drawing;

namespace Kalgee.Infrastructure.Barcodes;

/// <summary>
/// The label PDF, drawn with MigraDoc (TS-019 step 7): A4 sheets of 3 x 8 labels, or one 50 x 25 mm page a label.
/// shortcut(BE-061): the layouts are a first guess (OQ-44) and a long Code 128 text gives bars too narrow for some scanners;
/// upgrade when the label printer and paper are known.
/// </summary>
public sealed class LabelSheetPdfRenderer : ILabelSheetRenderer
{
    private const int Columns = 3;
    private const int Rows = 8;

    /// <summary>The widest a module is drawn, so that a short code is not stretched over the label.</summary>
    private const double MaxModuleMm = 0.4;

    private static readonly Size A4 = new(TextWidthMm: 64, BarcodeHeightMm: 16, NameSize: 8, CodeSize: 7);
    private static readonly Size Roll = new(TextWidthMm: 46, BarcodeHeightMm: 11, NameSize: 7, CodeSize: 6);

    private readonly IBarcodeRenderer _barcodes;

    public LabelSheetPdfRenderer(IBarcodeRenderer barcodes)
    {
        _barcodes = barcodes;
        EmbeddedFontResolver.Register();
    }

    public byte[] Render(LabelLayout layout, IReadOnlyList<LabelRun> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        var document = new Document();
        document.Info.Title = "Barcode labels";
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = EmbeddedFontResolver.Family;
        using var measure = XGraphics.CreateMeasureContext(new XSize(1000, 1000), XGraphicsUnit.Point, XPageDirection.Downwards);
        var size = layout == LabelLayout.A4Sheet ? A4 : Roll;
        var labels = runs.Select(run => Prepare(run, size, measure)).SelectMany(label => Enumerable.Repeat(label, label.Run.Count));

        if (layout == LabelLayout.Roll)
        {
            foreach (var label in labels)
            {
                var section = AddPage(document, widthMm: 50, heightMm: 25, sideMm: 2, topMm: 1.5);
                Draw(section.Elements, label, size);
            }
        }
        else
        {
            foreach (var page in labels.Chunk(Columns * Rows))
            {
                AddSheet(AddPage(document, widthMm: 210, heightMm: 297, sideMm: 0, topMm: 0.5), page, size);
            }
        }

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }

    private static Section AddPage(Document document, double widthMm, double heightMm, double sideMm, double topMm)
    {
        var section = document.AddSection();
        var page = section.PageSetup;
        page.PageWidth = Unit.FromMillimeter(widthMm);
        page.PageHeight = Unit.FromMillimeter(heightMm);
        page.LeftMargin = page.RightMargin = Unit.FromMillimeter(sideMm);
        page.TopMargin = Unit.FromMillimeter(topMm);
        page.BottomMargin = 0;
        return section;
    }

    private static void AddSheet(Section section, Label[] labels, Size size)
    {
        var table = section.AddTable();
        table.LeftPadding = table.RightPadding = Unit.FromMillimeter(3);
        table.TopPadding = Unit.FromMillimeter(4);
        table.Rows.LeftIndent = 0;
        for (var column = 0; column < Columns; column++)
        {
            table.AddColumn(Unit.FromMillimeter(70));
        }

        foreach (var line in labels.Chunk(Columns))
        {
            var row = table.AddRow();
            row.HeightRule = RowHeightRule.Exactly;
            row.Height = Unit.FromMillimeter(37);
            for (var column = 0; column < line.Length; column++)
            {
                Draw(row.Cells[column].Elements, line[column], size);
            }
        }
    }

    private static void Draw(DocumentElements elements, Label label, Size size)
    {
        if (label.Name is { } name)
        {
            Line(elements, name, size.NameSize);
        }

        var barcode = elements.AddParagraph();
        barcode.Format.Alignment = ParagraphAlignment.Center;
        var image = barcode.AddImage(label.Image);
        image.LockAspectRatio = false;
        image.Width = Unit.FromMillimeter(label.ImageWidthMm);
        image.Height = Unit.FromMillimeter(size.BarcodeHeightMm);

        Line(elements, label.Run.Value, label.CodeSize);
        if (label.Run.Price is { } price)
        {
            Line(elements, price, size.NameSize).Format.Font.Bold = true;
        }
    }

    private static Paragraph Line(DocumentElements elements, string text, double fontSize)
    {
        var paragraph = elements.AddParagraph(text);
        paragraph.Format.Alignment = ParagraphAlignment.Center;
        paragraph.Format.Font.Size = fontSize;
        return paragraph;
    }

    /// <summary>What is the same on every label of one product: its picture, and its texts fitted to one line each.</summary>
    private Label Prepare(LabelRun run, Size size, XGraphics measure)
    {
        var (matrix, _) = ZxingBarcodeRenderer.Encode(run.Symbology, run.Value);
        var width = run.Symbology == Symbology.Qr ? size.BarcodeHeightMm : Math.Min(size.TextWidthMm, matrix.Width * MaxModuleMm);
        var maxPoints = XUnit.FromMillimeter(size.TextWidthMm).Point;
        double Width(string text, double fontSize) => measure.MeasureString(text, new XFont(EmbeddedFontResolver.Family, fontSize)).Width;

        var name = run.Name;
        if (name is not null && Width(name, size.NameSize) > maxPoints)
        {
            var length = name.Length;
            while (length > 1 && Width(name[..length] + "...", size.NameSize) > maxPoints)
            {
                length--;
            }

            name = name[..length].TrimEnd() + "...";
        }

        // The encoded text is never cut: a long one is set smaller.
        var codeSize = size.CodeSize * Math.Min(1, maxPoints / Width(run.Value, size.CodeSize));
        var image = "base64:" + Convert.ToBase64String(_barcodes.Png(run.Symbology, run.Value, 4));
        return new Label(run, name, codeSize, image, width);
    }

    private sealed record Size(double TextWidthMm, double BarcodeHeightMm, double NameSize, double CodeSize);

    private sealed record Label(LabelRun Run, string? Name, double CodeSize, string Image, double ImageWidthMm);
}
