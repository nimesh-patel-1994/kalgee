using System.IO.Compression;
using System.Xml;

using Kalgee.Application.Common.Errors;
using Kalgee.Application.Imports;

namespace Kalgee.Infrastructure.Spreadsheets;

/// <summary>
/// Checks an xlsx archive before the workbook library opens it (SEC-BE-014): at most 100 entries, 50 MB unpacked in total and a
/// ratio of 100:1 for each entry. The entries are unpacked and counted, because the sizes written in the archive may lie.
/// Then the cells are counted (<see cref="XlsxSheetLimits"/>).
/// </summary>
internal static class XlsxZipLimits
{
    public const int MaxEntries = 100;

    public const long MaxUnpackedBytes = 50L * 1024 * 1024;

    public const int MaxRatio = 100;

    private const string ContentTypes = "[Content_Types].xml";

    public static void Check(byte[] content, int maxRows)
    {
        try
        {
            using var archive = new ZipArchive(new MemoryStream(content, writable: false), ZipArchiveMode.Read);
            if (archive.Entries.Count > MaxEntries)
            {
                throw Unreadable();
            }

            if (archive.GetEntry(ContentTypes) is null)
            {
                throw new UnsupportedFileTypeException("The file is a zip archive but not an Excel workbook.");
            }

            var buffer = new byte[81920];
            long total = 0;
            foreach (var entry in archive.Entries)
            {
                var allowed = Math.Max(entry.CompressedLength, 1) * MaxRatio;
                long unpacked = 0;
                using var stream = entry.Open();
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    unpacked += read;
                    total += read;
                    if (unpacked > allowed || total > MaxUnpackedBytes)
                    {
                        throw Unreadable();
                    }
                }
            }

            // Only now, when the sizes are known to be within the limits.
            XlsxSheetLimits.Check(archive, maxRows);
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException)
        {
            throw Unreadable();
        }
    }

    public static BusinessRuleException Unreadable() =>
        new(ImportProblemCodes.FileUnreadable, "The file could not be read. Copy the rows into a new template and upload it again.");
}
