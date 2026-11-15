using Kalgee.Application.Common.Paging;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Infrastructure.Persistence;

public static class PagingExtensions
{
    /// <summary>Sorts by the whitelisted key, counts, reads one bounded page (read-only) and wraps it in the paging envelope.</summary>
    public static async Task<PageResult<TOut>> ToPageResultAsync<TIn, TOut>(
        this IQueryable<TIn> query,
        PageRequest page,
        SortSpec<TIn> sort,
        System.Linq.Expressions.Expression<Func<TIn, TOut>> projection,
        CancellationToken cancellationToken)
        where TIn : class
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(sort);
        ArgumentNullException.ThrowIfNull(projection);

        var total = await query.LongCountAsync(cancellationToken);
        var items = await sort.Apply(query.AsNoTracking()).Skip(page.Skip).Take(page.PageSize).Select(projection).ToListAsync(cancellationToken);
        return PageResult<TOut>.From(items, page, total);
    }
}
