using Kalgee.Application.Common.Errors;

namespace Kalgee.Application.Common.Paging;

/// <summary>The <c>q</c> search text of a list: trimmed, lower case, at most 100 characters; null when empty.</summary>
public static class SearchTerm
{
    public const int MaxLength = 100;

    public static string? Parse(string? q)
    {
        if (string.IsNullOrWhiteSpace(q))
        {
            return null;
        }

#pragma warning disable CA1308 // compared with SQL lower()
        return q.Length <= MaxLength
            ? q.Trim().ToLowerInvariant()
            : throw new ValidationFailedException("q", $"q must have at most {MaxLength} characters.");
#pragma warning restore CA1308
#pragma warning restore CA1308
    }
}
