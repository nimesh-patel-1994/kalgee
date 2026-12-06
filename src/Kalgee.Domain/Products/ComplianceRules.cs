using System.Text.Json;

namespace Kalgee.Domain.Products;

public enum ComplianceFieldKind
{
    Text,
    LongText,
    Choice,
}

/// <summary>One field of a compliance profile (contract schema <c>ComplianceField</c>).</summary>
public sealed record ComplianceField(string Code, ComplianceFieldKind Kind, bool Required, IReadOnlyList<string> Choices)
{
    /// <summary>The fields of a profile as the seed keeps them (a JSON array).</summary>
    public static IReadOnlyList<ComplianceField> ParseAll(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        using var document = JsonDocument.Parse(json);
        return [.. document.RootElement.EnumerateArray().Select(field => new ComplianceField(
            field.GetProperty("code").GetString()!,
            field.GetProperty("type").GetString() switch
            {
                "long-text" => ComplianceFieldKind.LongText,
                "choice" => ComplianceFieldKind.Choice,
                _ => ComplianceFieldKind.Text,
            },
            field.GetProperty("required").GetBoolean(),
            field.TryGetProperty("choices", out var choices) ? [.. choices.EnumerateArray().Select(c => c.GetString()!)] : []))];
    }
}

/// <summary>The values a category's profile asks of a product (TS-016 step 6, REQ-083). Pure: no database, no framework.</summary>
public static class ComplianceRules
{
    public const int MaxTextLength = 200;

    public const int MaxLongTextLength = 2000;

    public const string FieldPrefix = "compliance.";

    /// <summary>
    /// What is wrong with <paramref name="values"/> (field code to text), by the key <c>compliance.&lt;code&gt;</c>. A code the
    /// profile does not have is refused, a required field must have text, and text and choices keep their limits.
    /// </summary>
    public static IReadOnlyDictionary<string, string[]> Validate(IReadOnlyList<ComplianceField> fields, IReadOnlyDictionary<string, string?> values)
    {
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(values);
        var errors = new Dictionary<string, string[]>();
        foreach (var code in values.Keys.Where(code => fields.All(f => f.Code != code)))
        {
            errors[FieldPrefix + code] = ["This category's profile has no such field."];
        }

        foreach (var field in fields)
        {
            var text = values.GetValueOrDefault(field.Code)?.Trim() ?? string.Empty;
            if (text.Length == 0)
            {
                if (field.Required)
                {
                    errors[FieldPrefix + field.Code] = ["This field is required for the category."];
                }

                continue;
            }

            var problem = field.Kind switch
            {
                ComplianceFieldKind.Choice when !field.Choices.Contains(text) => $"Choose one of: {string.Join(", ", field.Choices)}.",
                ComplianceFieldKind.Text when text.Length > MaxTextLength => $"Use at most {MaxTextLength} characters.",
                ComplianceFieldKind.LongText when text.Length > MaxLongTextLength => $"Use at most {MaxLongTextLength} characters.",
                _ => null,
            };
            if (problem is not null)
            {
                errors[FieldPrefix + field.Code] = [problem];
            }
        }

        return errors;
    }
}
