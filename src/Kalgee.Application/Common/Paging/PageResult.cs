namespace Kalgee.Application.Common.Paging;

/// <summary>Envelope of every paged list: items plus the paging fields of the contract (<c>PageMeta</c>).</summary>
public sealed record PageResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, long TotalCount, bool HasNextPage)
{
    public static PageResult<T> From(IReadOnlyList<T> items, PageRequest request, long totalCount)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new(items, request.Page, request.PageSize, totalCount, (long)request.Page * request.PageSize < totalCount);
    }
}
