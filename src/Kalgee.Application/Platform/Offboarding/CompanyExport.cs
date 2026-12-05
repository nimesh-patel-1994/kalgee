using System.IO.Compression;
using System.Text;

namespace Kalgee.Application.Platform.Offboarding;

/// <summary>One CSV of the export. Every value is already text; null is an empty cell.</summary>
public sealed record ExportTable(string Name, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string?>> Rows);

/// <summary>An uploaded file of the company, as it is stored.</summary>
public sealed record ExportFile(Guid Id, string ContentType, string StorageKey);

public sealed record CompanyExportData(IReadOnlyList<ExportTable> Tables, IReadOnlyList<ExportFile> Files);

/// <summary>
/// Reads what the export of one company holds: an allow-list of tables and columns, so that no password hash, token hash, push
/// token or secret can be part of it (SEC-BE-015).
/// </summary>
public interface ICompanyExportReader
{
    Task<CompanyExportData> ReadAsync(Guid companyId, CancellationToken cancellationToken);
}

/// <summary>CSV text that a spreadsheet does not run as a formula (SEC-BE-015).</summary>
public static class SafeCsv
{
    private const string FormulaStarts = "=+-@\t\r\n";

    public static string Cell(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var safe = FormulaStarts.Contains(value[0], StringComparison.Ordinal) ? "'" + value : value;
        return "\"" + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }

    public static void Write(TextWriter writer, ExportTable table)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(table);
        foreach (var row in table.Rows.Prepend(table.Columns))
        {
            writer.Write(string.Join(',', row.Select(Cell)));
            writer.Write("\r\n");
        }
    }
}

/// <summary>The zip: one CSV per table and the uploaded files, named by their ids and never by what a user typed.</summary>
public static class ExportArchive
{
    public static async Task<byte[]> BuildAsync(CompanyExportData data, Func<string, Stream?> openFile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(openFile);
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var table in data.Tables)
            {
                // With a byte order mark, so that a spreadsheet reads the text as UTF-8.
                await using var writer = new StreamWriter(await zip.CreateEntry($"{table.Name}.csv").OpenAsync(cancellationToken), new UTF8Encoding(true));
                SafeCsv.Write(writer, table);
            }

            foreach (var file in data.Files)
            {
                // A file that cannot be read fails the export, and a failed export blocks the deletion.
                await using var content = openFile(file.StorageKey)
                    ?? throw new FileNotFoundException($"The content of file {file.Id} is missing from the storage.");
                await using var entry = await zip.CreateEntry($"files/{file.Id:N}{Extension(file.ContentType)}").OpenAsync(cancellationToken);
                await content.CopyToAsync(entry, cancellationToken);
            }
        }

        return buffer.ToArray();
    }

    private static string Extension(string contentType) => contentType switch
    {
        "image/png" => ".png",
        "image/jpeg" => ".jpg",
        "image/webp" => ".webp",
        _ => ".bin",
    };
}
