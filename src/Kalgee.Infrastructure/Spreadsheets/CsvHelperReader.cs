using System.Globalization;
using System.Text;

using CsvHelper;
using CsvHelper.Configuration;

using Kalgee.Application.Imports;
using Kalgee.Domain.Importing;

namespace Kalgee.Infrastructure.Spreadsheets;

/// <summary>Comma-separated UTF-8 text, with or without a byte order mark. Every cell is plain text.</summary>
internal static class CsvHelperReader
{
    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <returns>Null when the bytes are not UTF-8 text.</returns>
    public static string? Decode(byte[] content)
    {
        if (content.AsSpan().Contains((byte)0))
        {
            return null;
        }

        try
        {
            var start = content.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
            return Strict.GetString(content, start, content.Length - start);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    public static SheetData Read(string text, int maxRows)
    {
        // Before the parser, which would first build a record of millions of fields.
        if (HasTooManyColumns(text))
        {
            throw XlsxZipLimits.Unreadable();
        }

        var configuration = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            Delimiter = ",",
            // Blank lines count, so that the row numbers are those of a spreadsheet.
            IgnoreBlankLines = false,
        };
        using var parser = new CsvParser(new StringReader(text), configuration);
        IReadOnlyList<string> header = [];
        var rows = new List<SheetRow>();
        try
        {
            while (parser.Read())
            {
                var record = parser.Record!;
                if (record.Length > ImportLimits.MaxColumns)
                {
                    throw XlsxZipLimits.Unreadable();
                }

                if (parser.Row == 1)
                {
                    header = record;
                }
                else if (record.Any(c => !string.IsNullOrWhiteSpace(c)))
                {
                    if (rows.Count == maxRows)
                    {
                        throw SpreadsheetReader.TooManyRows(maxRows);
                    }

                    rows.Add(new SheetRow(parser.Row, [.. record.Select(c => new SheetCell(c))]));
                }
            }
        }
        catch (CsvHelperException)
        {
            throw XlsxZipLimits.Unreadable();
        }

        return new SheetData(ImportFormat.Csv, header, rows);
    }

    /// <summary>Counts the separators of each record; those inside a quoted field do not count.</summary>
    private static bool HasTooManyColumns(string text)
    {
        var separators = 0;
        var quoted = false;
        var fieldStart = true;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c != '"')
                {
                    continue;
                }

                if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    i++;
                }
                else
                {
                    quoted = false;
                }

                continue;
            }

            if (c == '"' && fieldStart)
            {
                quoted = true;
            }
            else if (c == ',' && ++separators == ImportLimits.MaxColumns)
            {
                return true;
            }
            else if (c is '\r' or '\n')
            {
                separators = 0;
            }

            fieldStart = c is ',' or '\r' or '\n';
        }

        return false;
    }
}
