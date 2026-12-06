using System.Globalization;

using ClosedXML.Excel;

using Kalgee.Application.Imports;
using Kalgee.Domain.Importing;

namespace Kalgee.Infrastructure.Spreadsheets;

/// <summary>The first worksheet of a workbook as text. Nothing is evaluated: the value of a formula cell is never asked for.</summary>
internal static class ClosedXmlReader
{
    public static SheetData Read(byte[] content, int maxRows)
    {
        try
        {
            using var workbook = new XLWorkbook(new MemoryStream(content, writable: false));
            var sheet = workbook.Worksheets.OrderBy(w => w.Position).First();
            IReadOnlyList<string> header = [];
            var rows = new List<SheetRow>();
            foreach (var row in sheet.RowsUsed(XLCellsUsedOptions.Contents))
            {
                var used = row.CellsUsed(XLCellsUsedOptions.Contents).ToList();
                var width = used.Count == 0 ? 0 : used.Max(c => c.Address.ColumnNumber);
                if (width > ImportLimits.MaxColumns)
                {
                    throw XlsxZipLimits.Unreadable();
                }

                var cells = Enumerable.Range(0, width).Select(_ => new SheetCell(string.Empty)).ToArray();
                foreach (var cell in used)
                {
                    cells[cell.Address.ColumnNumber - 1] = ToCell(cell);
                }

                if (row.RowNumber() == 1)
                {
                    header = [.. cells.Select(c => c.Text)];
                }
                else if (cells.Any(c => c.IsFormula || !string.IsNullOrWhiteSpace(c.Text)))
                {
                    if (rows.Count == maxRows)
                    {
                        throw SpreadsheetReader.TooManyRows(maxRows);
                    }

                    rows.Add(new SheetRow(row.RowNumber(), cells));
                }
            }

            return new SheetData(ImportFormat.Xlsx, header, rows);
        }
        catch (Exception ex) when (ex is not Application.Common.Errors.AppException)
        {
            // The library reports a damaged workbook with many exception types. Running out of memory here is the file's doing too.
            throw XlsxZipLimits.Unreadable();
        }
    }

    private static SheetCell ToCell(IXLCell cell)
    {
        if (cell.HasFormula)
        {
            return new SheetCell("=" + cell.FormulaA1, IsFormula: true);
        }

        var value = cell.Value;
        return new SheetCell(value.Type switch
        {
            XLDataType.Text => value.GetText(),
            XLDataType.Number => Number(value.GetNumber()),
            XLDataType.Boolean => value.GetBoolean() ? "true" : "false",
            XLDataType.DateTime => value.GetDateTime() is var date && date.TimeOfDay == TimeSpan.Zero
                ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : date.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            XLDataType.TimeSpan => value.GetTimeSpan().ToString("c", CultureInfo.InvariantCulture),
            XLDataType.Blank => string.Empty,
            _ => value.ToString(CultureInfo.InvariantCulture),
        });
    }

    /// <summary>As typed: through <c>decimal</c>, so that 0.001 does not become 1E-03.</summary>
    private static string Number(double number) => Math.Abs(number) < 1e27
        ? ((decimal)number).ToString(CultureInfo.InvariantCulture)
        : number.ToString(CultureInfo.InvariantCulture);
}
