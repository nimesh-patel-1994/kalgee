using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Importing;

namespace Kalgee.Application.Imports;

/// <summary>A row as it is stored at upload: its cells by column key and what is wrong with the cells themselves.</summary>
public sealed record ParsedRow(int Number, Dictionary<string, string?> Values, IReadOnlyList<ImportRowErrorDto> Errors);

public sealed record ParsedFile(ImportFormat Format, IReadOnlyList<ParsedRow> Rows);

/// <summary>Turns an uploaded file into the rows of a definition (TS-015 step 3).</summary>
public static class ImportFileParser
{
    private const string FormulaStarts = "=+-@";

    public static ParsedFile Parse(ISpreadsheetReader reader, string fileName, byte[] content, IReadOnlyList<ImportColumn> columns)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(columns);
        if (content.Length > ImportLimits.MaxFileBytes)
        {
            throw new PayloadTooLargeException(ImportLimits.MaxFileBytes);
        }

        var sheet = reader.Read(fileName, content, ImportLimits.MaxRows);
        var keys = MapHeader(sheet, columns);
        if (sheet.Rows.Count == 0)
        {
            throw new BusinessRuleException(ImportProblemCodes.ImportEmpty, "The file has no data rows.");
        }

        return new ParsedFile(sheet.Format, [.. sheet.Rows.Select(row => ToRow(row, keys))]);
    }

    /// <summary>A value as it is kept: trimmed, without the <c>'</c> that made an exported cell formula-safe.</summary>
    public static string? Normalise(string? text)
    {
        var value = text?.Trim() ?? string.Empty;
        if (value.Length > 1 && value[0] == '\'' && FormulaStarts.Contains(value[1], StringComparison.Ordinal))
        {
            value = value[1..];
        }

        return value.Length == 0 ? null : value;
    }

    /// <summary>The column key of each cell position; null where the header and every cell are empty.</summary>
    private static string?[] MapHeader(SheetData sheet, IReadOnlyList<ImportColumn> columns)
    {
        var width = Math.Max(sheet.Header.Count, sheet.Rows.Select(r => r.Cells.Count).DefaultIfEmpty().Max());
        var keys = new string?[width];
        var unknown = new List<string>();
        for (var i = 0; i < width; i++)
        {
            var header = i < sheet.Header.Count ? sheet.Header[i].Trim() : string.Empty;
            if (header.Length == 0)
            {
                if (sheet.Rows.Any(r => i < r.Cells.Count && !string.IsNullOrWhiteSpace(r.Cells[i].Text)))
                {
                    unknown.Add($"(column {i + 1})");
                }

                continue;
            }

            var key = columns.FirstOrDefault(c => string.Equals(c.Key, header, StringComparison.OrdinalIgnoreCase))?.Key;
            if (key is null || keys.Contains(key))
            {
                unknown.Add(header.Length > ImportLimits.MaxCellLength ? header[..ImportLimits.MaxCellLength] : header);
            }
            else
            {
                keys[i] = key;
            }
        }

        var missing = columns.Where(c => c.Required && !keys.Contains(c.Key)).Select(c => c.Key).ToArray();
        if (missing.Length == 0 && unknown.Count == 0)
        {
            return keys;
        }

        // A file without any header row is empty rather than wrong.
        if (sheet.Header.All(string.IsNullOrWhiteSpace) && sheet.Rows.Count == 0)
        {
            throw new BusinessRuleException(ImportProblemCodes.ImportEmpty, "The file has no data rows.");
        }

        throw new BusinessRuleException(ImportProblemCodes.TemplateMismatch, "The columns of the file do not match the template.")
        {
            Extensions = new Dictionary<string, object> { ["missingColumns"] = missing, ["unknownColumns"] = unknown.Take(ImportLimits.MaxFixedValues).ToArray() },
        };
    }

    private static ParsedRow ToRow(SheetRow row, string?[] keys)
    {
        var values = new Dictionary<string, string?>();
        var errors = new List<ImportRowErrorDto>();
        for (var i = 0; i < keys.Length; i++)
        {
            if (keys[i] is not { } key)
            {
                continue;
            }

            var cell = i < row.Cells.Count ? row.Cells[i] : new SheetCell(string.Empty);
            var value = cell.IsFormula ? cell.Text : Normalise(cell.Text);
            if (cell.IsFormula)
            {
                errors.Add(new ImportRowErrorDto(ImportProblemCodes.FormulaNotAllowed, "The cell holds a formula. Enter the value itself.") { Column = key });
            }

            if (value is { Length: > ImportLimits.MaxCellLength })
            {
                errors.Add(new ImportRowErrorDto(ImportProblemCodes.ValueTooLong, $"The value is longer than {ImportLimits.MaxCellLength} characters.") { Column = key });
                value = value[..ImportLimits.MaxCellLength];
            }

            values[key] = value;
        }

        return new ParsedRow(row.Number, values, errors);
    }
}
