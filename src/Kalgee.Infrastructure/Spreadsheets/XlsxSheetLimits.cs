using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml;

using Kalgee.Application.Imports;

namespace Kalgee.Infrastructure.Spreadsheets;

/// <summary>
/// Bounds what the workbook library will hold in memory, by streaming the parts of an archive that passed the size limits
/// (SEC-BE-014). Worksheets and shared strings are known by their root element, whatever the part is called. All worksheets
/// together hold at most <see cref="MaxCellElements"/> cells and <see cref="MaxRowElements"/> rows, with or without a value;
/// the shared strings are at most <see cref="MaxCellElements"/>, each at most <see cref="MaxStringLength"/> characters. The first
/// worksheet has values in at most <see cref="ImportLimits.MaxColumns"/> columns, and is refused here above twice the row limit of
/// rows with a value below the header; the margin is for rows of blank text, which the exact count of the reader leaves out.
/// The library expands some ranges on load, so array and data table formulas are refused, and the areas of hyperlinks and the
/// rows of tables are bounded; so are the numbers of defined names and of merged and validated ranges, which cost time or memory.
/// </summary>
internal static partial class XlsxSheetLimits
{
    /// <summary>5,000 rows and a header of 100 columns are 500,100; the rest is room for formatting and further sheets.</summary>
    private const int MaxCellElements = 600_000;

    private const int MaxRowElements = 100_000;

    /// <summary>
    /// Over all sheets: a link in every row and in one more column, as Excel makes of typed email addresses. 20,000 hyperlinked
    /// cells take the library about 2.5 s, 200,000 take minutes.
    /// </summary>
    private const int MaxHyperlinkCells = 2 * ImportLimits.MaxRows;

    /// <summary>Columns covered by column settings, over all sheets; the library expands each span, 20,000 full spans take a minute.</summary>
    private const int MaxColumnSettings = 500_000;

    /// <summary>A column span that ends here is the rest of the sheet, which counts once.</summary>
    private const int LastColumn = 16_384;

    /// <summary>Over all tables; one table over every row of a sheet takes about 580 MB.</summary>
    private const int MaxTableRows = 100_000;

    /// <summary>Loading them grows with the square of their number: 10,000 take about 1.5 s, 100,000 over 90 s.</summary>
    private const int MaxDefinedNames = 10_000;

    /// <summary>Merged and data validation ranges together; 500,000 take about 9 s and over 600 MB.</summary>
    private const int MaxRangeElements = 100_000;

    /// <summary>What Excel itself allows in a cell.</summary>
    private const int MaxStringLength = 32_767;

    private const string WorkbookPart = "xl/workbook.xml";

    private const string WorkbookRelations = "xl/_rels/workbook.xml.rels";

    public static void Check(ZipArchive archive, int maxRows)
    {
        var first = FirstSheet(archive);
        var totals = new Totals();
        foreach (var entry in archive.Entries)
        {
            try
            {
                using var reader = Open(entry);
                if (reader.MoveToContent() != XmlNodeType.Element)
                {
                    continue;
                }

                if (reader.LocalName == "worksheet")
                {
                    // When the first sheet cannot be told, every sheet is held to its limits.
                    var isFirst = first is null || string.Equals(entry.FullName, first, StringComparison.OrdinalIgnoreCase);
                    ReadSheet(reader, totals, isFirst ? maxRows : null);
                }
                else if (reader.LocalName == "sst")
                {
                    ReadStrings(reader, totals);
                }
                else if (reader.LocalName == "table")
                {
                    totals.TableRows += RangeOf(reader.GetAttribute("ref")).Rows;
                    if (totals.TableRows > MaxTableRows)
                    {
                        throw XlsxZipLimits.Unreadable();
                    }
                }
                else if (reader.LocalName == "workbook")
                {
                    CountNames(reader, totals);
                }
            }
            catch (XmlException) when (!entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            {
                // A picture or another part that is not XML.
            }
        }
    }

    /// <param name="reader">At the root of a worksheet.</param>
    /// <param name="totals">The counts over all parts.</param>
    /// <param name="maxRows">The row limit of the first sheet; null for another sheet.</param>
    private static void ReadSheet(XmlReader reader, Totals totals, int? maxRows)
    {
        var row = 0;
        var column = 0;
        var valueRows = 0;
        var inCell = false;
        var counted = false;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.LocalName == "c")
            {
                inCell = false;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            switch (reader.LocalName)
            {
                case "row":
                    if (++totals.Rows > MaxRowElements)
                    {
                        throw XlsxZipLimits.Unreadable();
                    }

                    row = int.TryParse(reader.GetAttribute("r"), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : row + 1;
                    column = 0;
                    counted = false;
                    break;
                case "c":
                    if (++totals.Cells > MaxCellElements)
                    {
                        throw XlsxZipLimits.Unreadable();
                    }

                    column = ColumnOf(reader.GetAttribute("r")) ?? column + 1;
                    inCell = !reader.IsEmptyElement;
                    break;
                // The library writes a cell for every position of such a range.
                case "f" when reader.GetAttribute("t") is "array" or "dataTable":
                    throw XlsxZipLimits.Unreadable();
                case "hyperlink":
                    var area = RangeOf(reader.GetAttribute("ref"));
                    totals.HyperlinkCells += (long)area.Rows * area.Columns;
                    if (totals.HyperlinkCells > MaxHyperlinkCells)
                    {
                        throw XlsxZipLimits.Unreadable();
                    }

                    break;
                // The library makes one validation for every range of the list.
                case "mergeCell" or "dataValidation":
                    var ranges = reader.LocalName == "dataValidation"
                        ? Math.Max(1, reader.GetAttribute("sqref")?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length ?? 0)
                        : 1;
                    totals.Ranges += ranges;
                    if (totals.Ranges > MaxRangeElements)
                    {
                        throw XlsxZipLimits.Unreadable();
                    }

                    break;
                case "col":
                    totals.ColumnSettings += SpanOf(reader.GetAttribute("min"), reader.GetAttribute("max"));
                    if (totals.ColumnSettings > MaxColumnSettings)
                    {
                        throw XlsxZipLimits.Unreadable();
                    }

                    break;
                case "v" or "f" or "is" when inCell && maxRows is { } limit:
                    if (column > ImportLimits.MaxColumns)
                    {
                        throw XlsxZipLimits.Unreadable();
                    }

                    if (!counted && row > 1)
                    {
                        counted = true;
                        if (++valueRows > 2 * limit)
                        {
                            throw SpreadsheetReader.TooManyRows(limit);
                        }
                    }

                    break;
            }
        }
    }

    /// <summary>The columns of a column setting; anything but two column numbers in order makes the file unreadable.</summary>
    private static int SpanOf(string? min, string? max) =>
        int.TryParse(min, NumberStyles.None, CultureInfo.InvariantCulture, out var first)
        && int.TryParse(max, NumberStyles.None, CultureInfo.InvariantCulture, out var last)
        && first >= 1 && last >= first && last <= LastColumn
            ? last == LastColumn ? 1 : last - first + 1
            : throw XlsxZipLimits.Unreadable();

    private static void CountNames(XmlReader reader, Totals totals)
    {
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "definedName" && ++totals.Names > MaxDefinedNames)
            {
                throw XlsxZipLimits.Unreadable();
            }
        }
    }

    /// <summary>The size of a range such as <c>A3</c> or <c>A3:CV20</c>; anything else makes the file unreadable.</summary>
    private static (int Rows, int Columns) RangeOf(string? reference)
    {
        var match = RangeReference().Match(reference ?? string.Empty);
        if (!match.Success)
        {
            throw XlsxZipLimits.Unreadable();
        }

        var (column, row) = (ColumnOf(match.Groups[1].Value)!.Value, int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture));
        var (lastColumn, lastRow) = match.Groups[3].Success
            ? (ColumnOf(match.Groups[3].Value)!.Value, int.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture))
            : (column, row);
        return (Math.Abs(lastRow - row) + 1, Math.Abs(lastColumn - column) + 1);
    }

    [GeneratedRegex(@"^\$?([A-Za-z]{1,3})\$?([0-9]{1,7})(?::\$?([A-Za-z]{1,3})\$?([0-9]{1,7}))?\z")]
    private static partial Regex RangeReference();

    private static void ReadStrings(XmlReader reader, Totals totals)
    {
        var length = 0;
        var inText = false;
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element when reader.LocalName == "si":
                    if (++totals.Strings > MaxCellElements)
                    {
                        throw XlsxZipLimits.Unreadable();
                    }

                    length = 0;
                    break;
                case XmlNodeType.Element when reader.LocalName == "t":
                    inText = !reader.IsEmptyElement;
                    break;
                case XmlNodeType.EndElement when reader.LocalName == "t":
                    inText = false;
                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace when inText:
                    length += reader.Value.Length;
                    if (length > MaxStringLength)
                    {
                        throw XlsxZipLimits.Unreadable();
                    }

                    break;
            }
        }
    }

    /// <summary>The part of the first sheet of the workbook, or null when the usual parts do not name it.</summary>
    private static string? FirstSheet(ZipArchive archive)
    {
        var id = Find(archive, WorkbookPart, "sheet", reader =>
            reader.GetAttribute("id", "http://schemas.openxmlformats.org/officeDocument/2006/relationships")
            ?? reader.GetAttribute("id", "http://purl.oclc.org/ooxml/officeDocument/relationships"));
        if (id is null)
        {
            return null;
        }

        var target = Find(archive, WorkbookRelations, "Relationship", reader => reader.GetAttribute("Id") == id ? reader.GetAttribute("Target") : null);
        return target is null ? null
            : target.StartsWith('/') ? target[1..]
            : "xl/" + target;
    }

    private static string? Find(ZipArchive archive, string part, string element, Func<XmlReader, string?> value)
    {
        if (archive.GetEntry(part) is not { } entry)
        {
            return null;
        }

        using var reader = Open(entry);
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == element && value(reader) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static XmlReader Open(ZipArchiveEntry entry) =>
        XmlReader.Create(entry.Open(), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CloseInput = true });

    /// <summary>The column number of a cell reference such as <c>AB12</c>; null without letters.</summary>
    private static int? ColumnOf(string? reference)
    {
        var column = 0;
        foreach (var c in reference ?? string.Empty)
        {
            if (!char.IsAsciiLetter(c))
            {
                break;
            }

            // Capped, so that a long run of letters cannot overflow.
            column = Math.Min((column * 26) + (char.ToUpperInvariant(c) - 'A' + 1), 1_000_000);
        }

        return column == 0 ? null : column;
    }

    private sealed class Totals
    {
        public int Cells { get; set; }

        public int Rows { get; set; }

        public int Strings { get; set; }

        public long HyperlinkCells { get; set; }

        public long TableRows { get; set; }

        public int Ranges { get; set; }

        public long ColumnSettings { get; set; }

        public int Names { get; set; }
    }
}
