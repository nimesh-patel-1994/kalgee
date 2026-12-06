using System.Globalization;
using System.Text;
using System.Xml;

using ClosedXML.Excel;

using CsvHelper;
using CsvHelper.Configuration;

using Kalgee.Application.Common;
using Kalgee.Application.Imports;
using Kalgee.Domain.Importing;

namespace Kalgee.Infrastructure.Spreadsheets;

/// <summary>Writes xlsx (ClosedXML) and CSV (CsvHelper); every cell is text and goes through <see cref="SafeCsv.Protect"/>.</summary>
public sealed class SpreadsheetWriter : ISpreadsheetWriter
{
    private const string TextFormat = "@";

    public byte[] Write(ImportFormat format, string sheetName, IReadOnlyList<string> header, IReadOnlyList<IReadOnlyList<string?>> rows)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(rows);
        if (format == ImportFormat.Csv)
        {
            return Csv(rows.Prepend(header));
        }

        using var workbook = new XLWorkbook();
        Fill(workbook.Worksheets.Add(sheetName), rows.Prepend(header));
        return Save(workbook);
    }

    public byte[] WriteTemplate(ImportFormat format, string sheetName, IReadOnlyList<ImportColumn> columns, IReadOnlyList<IReadOnlyList<string>> examples)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(examples);
        IReadOnlyList<string> header = [.. columns.Select(c => c.Key)];
        if (format == ImportFormat.Csv)
        {
            return Csv([header]);
        }

        using var workbook = new XLWorkbook();
        // The first sheet is the one an upload reads.
        Fill(workbook.Worksheets.Add(sheetName), [header]);
        Fill(workbook.Worksheets.Add("Example"), examples.Cast<IReadOnlyList<string?>>().Prepend(header));
        Fill(
            workbook.Worksheets.Add("Instructions"),
            columns.Select(c => (IReadOnlyList<string?>)[c.Key, c.Required ? "required" : "optional", c.Description])
                .Prepend(["Column", "Required", "Description"]));
        return Save(workbook);
    }

    private static void Fill(IXLWorksheet sheet, IEnumerable<IReadOnlyList<string?>> rows)
    {
        var number = 0;
        var width = 0;
        foreach (var row in rows)
        {
            number++;
            width = Math.Max(width, row.Count);
            for (var i = 0; i < row.Count; i++)
            {
                if (string.IsNullOrEmpty(row[i]))
                {
                    continue;
                }

                var cell = sheet.Cell(number, i + 1);
                var text = SafeCsv.Protect(Clean(row[i]!));
                cell.Value = text;
                // A value that starts with ' keeps it as part of the text.
                if (text.StartsWith('\'') && cell.GetText() != text)
                {
                    cell.Value = "'" + text;
                }
            }
        }

        // Codes, pincodes and numbers typed into the sheet stay as typed.
        for (var i = 1; i <= width; i++)
        {
            sheet.Column(i).Style.NumberFormat.Format = TextFormat;
            sheet.Column(i).Width = 22;
        }
    }

    /// <summary>Without the characters an XML document cannot hold.</summary>
    private static string Clean(string text) =>
        text.All(XmlConvert.IsXmlChar) ? text : new string([.. text.Where(c => XmlConvert.IsXmlChar(c) || char.IsSurrogate(c))]);

    private static byte[] Save(XLWorkbook workbook)
    {
        using var buffer = new MemoryStream();
        workbook.SaveAs(buffer);
        return buffer.ToArray();
    }

    private static byte[] Csv(IEnumerable<IReadOnlyList<string?>> rows)
    {
        using var buffer = new MemoryStream();
        using (var text = new StreamWriter(buffer, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), leaveOpen: true))
        using (var csv = new CsvWriter(text, new CsvConfiguration(CultureInfo.InvariantCulture) { NewLine = "\r\n" }))
        {
            foreach (var row in rows)
            {
                foreach (var value in row)
                {
                    csv.WriteField(SafeCsv.Protect(value));
                }

                csv.NextRecord();
            }
        }

        return buffer.ToArray();
    }
}
