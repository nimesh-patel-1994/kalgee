using System.Linq.Expressions;

using Kalgee.Application.Common.Errors;

namespace Kalgee.Application.Common.Paging;

/// <summary>
/// Sort parameter (<c>field</c> ascending, <c>-field</c> descending) checked against a per-query whitelist (SD-107);
/// any other field is a 400, so clients cannot sort by unindexed or hidden columns.
/// </summary>
public sealed class SortSpec<T>
{
    private readonly Expression<Func<T, object?>> _key;
    private readonly bool _descending;

    private SortSpec(Expression<Func<T, object?>> key, bool descending)
    {
        _key = key;
        _descending = descending;
    }

    /// <param name="sort">Raw query value, or null for the default.</param>
    /// <param name="whitelist">Allowed field names (case-insensitive) and their key selectors.</param>
    /// <param name="defaultSort">Field used when <paramref name="sort"/> is empty.</param>
    public static SortSpec<T> Parse(string? sort, IReadOnlyDictionary<string, Expression<Func<T, object?>>> whitelist, string defaultSort)
    {
        ArgumentNullException.ThrowIfNull(whitelist);
        var raw = string.IsNullOrWhiteSpace(sort) ? defaultSort : sort.Trim();
        var descending = raw.StartsWith('-');
        var field = descending ? raw[1..] : raw;
        var match = whitelist.FirstOrDefault(p => string.Equals(p.Key, field, StringComparison.OrdinalIgnoreCase));
        if (match.Value is null)
        {
            var allowed = string.Join(", ", whitelist.Keys);
            throw new ValidationFailedException("sort", $"sort must be one of: {allowed} (prefix - for descending).");
        }

        return new SortSpec<T>(match.Value, descending);
    }

    public IOrderedQueryable<T> Apply(IQueryable<T> query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return _descending ? query.OrderByDescending(_key) : query.OrderBy(_key);
    }
}
