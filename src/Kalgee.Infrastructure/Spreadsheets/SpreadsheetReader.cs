using Kalgee.Application.Common.Errors;
using Kalgee.Application.Imports;

namespace Kalgee.Infrastructure.Spreadsheets;

/// <summary>Chooses the reader by the extension and the content together; anything else is a 415 (SEC-BE-014).</summary>
public sealed class SpreadsheetReader : ISpreadsheetReader
{
    private static readonly byte[] ZipSignature = [0x50, 0x4B, 0x03, 0x04];

    public SheetData Read(string fileName, byte[] content, int maxRows)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(content);
        var zip = content.AsSpan().StartsWith(ZipSignature);
        if (fileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase) && zip)
        {
            XlsxZipLimits.Check(content, maxRows);
            return ClosedXmlReader.Read(content, maxRows);
        }

        return fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) && !zip && CsvHelperReader.Decode(content) is { } text
            ? CsvHelperReader.Read(text, maxRows)
            : throw new UnsupportedFileTypeException("Use an Excel (.xlsx) or UTF-8 CSV file.");
    }

    internal static BusinessRuleException TooManyRows(int maxRows) =>
        new(ImportProblemCodes.ImportTooManyRows, $"The file has more than {maxRows} rows. Split it and upload the parts.")
        {
            Extensions = new Dictionary<string, object> { ["maxRows"] = maxRows },
        };
}
