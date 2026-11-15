using Kalgee.Application.Common.Errors;

namespace Kalgee.Application.Common.Paging;

/// <summary>Paging standard for every list (SD-107): page from 1, pageSize 1..100, default 25.</summary>
public sealed record PageRequest
{
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 100;

    private PageRequest(int page, int pageSize)
    {
        Page = page;
        PageSize = pageSize;
    }

    public int Page { get; }

    public int PageSize { get; }

    public int Skip => (Page - 1) * PageSize;

    /// <summary>Builds a request from optional query values; out-of-range values are a 400 (<c>validation-failed</c>).</summary>
    public static PageRequest Create(int? page, int? pageSize)
    {
        var errors = new Dictionary<string, string[]>();
        if (page is < 1)
        {
            errors["page"] = ["page must be 1 or more."];
        }

        if (pageSize is < 1 or > MaxPageSize)
        {
            errors["pageSize"] = [$"pageSize must be between 1 and {MaxPageSize}."];
        }

        if (errors.Count > 0)
        {
            throw new ValidationFailedException(errors);
        }

        return new PageRequest(page ?? 1, pageSize ?? DefaultPageSize);
    }
}
