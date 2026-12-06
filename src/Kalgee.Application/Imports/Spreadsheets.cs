using Kalgee.Domain.Importing;

namespace Kalgee.Application.Imports;

/// <summary>A cell read as text. A formula is never evaluated; its text starts with <c>=</c>.</summary>
public sealed record SheetCell(string Text, bool IsFormula = false);

/// <summary>A line of the file that holds something. The header is line 1.</summary>
public sealed record SheetRow(int Number, IReadOnlyList<SheetCell> Cells);

public sealed record SheetData(ImportFormat Format, IReadOnlyList<string> Header, IReadOnlyList<SheetRow> Rows);

/// <summary>A file to download.</summary>
#pragma warning disable CA1819 // the bytes of a rendered file
public sealed record SpreadsheetFile(byte[] Content, string ContentType, string FileName);
#pragma warning restore CA1819

public interface ISpreadsheetReader
{
    /// <summary>
    /// The header and the non-empty rows of the first sheet of an xlsx or UTF-8 csv file. The type comes from the extension and the
    /// content together (415). An unreadable or oversized archive is <c>file-unreadable</c>, no header <c>import-empty</c>, more rows
    /// than <paramref name="maxRows"/> <c>import-too-many-rows</c> (all 422).
    /// </summary>
    SheetData Read(string fileName, byte[] content, int maxRows);
}

/// <summary>Writes text cells only; every cell is made formula-safe (SEC-BE-014).</summary>
public interface ISpreadsheetWriter
{
    /// <summary>One sheet (or the CSV, UTF-8 with a byte order mark and CRLF) with the header and the rows.</summary>
    byte[] Write(ImportFormat format, string sheetName, IReadOnlyList<string> header, IReadOnlyList<IReadOnlyList<string?>> rows);

    /// <summary>The empty template; xlsx adds an Example and an Instructions sheet.</summary>
    byte[] WriteTemplate(ImportFormat format, string sheetName, IReadOnlyList<ImportColumn> columns, IReadOnlyList<IReadOnlyList<string>> examples);
}
