using System.Linq.Expressions;

using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;

namespace Kalgee.UnitTests.Paging;

public sealed class PagingTests
{
    private sealed record Row(string Name, int Size);

    private static readonly Dictionary<string, Expression<Func<Row, object?>>> Whitelist = new()
    {
        ["name"] = r => r.Name,
        ["size"] = r => r.Size,
    };

    [Fact]
    [Trait("Scenario", "BE-T-013")]
    public void Create_NoParameters_ReturnsFirstPageOf25()
    {
        var request = PageRequest.Create(null, null);

        Assert.Equal(1, request.Page);
        Assert.Equal(25, request.PageSize);
        Assert.Equal(0, request.Skip);
    }

    [Theory]
    [Trait("Scenario", "BE-T-014")]
    [InlineData(1, 101, "pageSize")]
    [InlineData(0, 25, "page")]
    [InlineData(-3, 25, "page")]
    [InlineData(1, 0, "pageSize")]
    public void Create_OutOfRange_ThrowsValidationFailedForTheField(int page, int pageSize, string field)
    {
        var ex = Assert.Throws<ValidationFailedException>(() => PageRequest.Create(page, pageSize));

        Assert.True(ex.Errors.ContainsKey(field));
    }

    [Fact]
    [Trait("Scenario", "BE-T-014")]
    public void Create_Boundaries_Accepted()
    {
        Assert.Equal(100, PageRequest.Create(1, 100).PageSize);
        Assert.Equal(50, PageRequest.Create(3, 25).Skip);
    }

    [Theory]
    [InlineData(1, 25, 30, true)]
    [InlineData(2, 25, 30, false)]
    [InlineData(1, 25, 25, false)]
    [InlineData(1, 25, 0, false)]
    public void From_ComputesHasNextPage(int page, int pageSize, long total, bool hasNext)
    {
        var result = PageResult<int>.From([], PageRequest.Create(page, pageSize), total);

        Assert.Equal(hasNext, result.HasNextPage);
        Assert.Equal(total, result.TotalCount);
    }

    [Theory]
    [Trait("Scenario", "BE-T-015")]
    [InlineData("password")]
    [InlineData("-companyId")]
    [InlineData("name;drop table")]
    public void Parse_FieldNotInWhitelist_ThrowsValidationFailed(string sort)
    {
        var ex = Assert.Throws<ValidationFailedException>(() => SortSpec<Row>.Parse(sort, Whitelist, "name"));

        Assert.True(ex.Errors.ContainsKey("sort"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-015")]
    public void Apply_AscendingDescendingAndDefault_OrderRows()
    {
        var rows = new[] { new Row("b", 2), new Row("c", 1), new Row("a", 3) }.AsQueryable();

        Assert.Equal(["a", "b", "c"], SortSpec<Row>.Parse(null, Whitelist, "name").Apply(rows).Select(r => r.Name));
        Assert.Equal(["c", "b", "a"], SortSpec<Row>.Parse("-name", Whitelist, "name").Apply(rows).Select(r => r.Name));
        Assert.Equal(["c", "b", "a"], SortSpec<Row>.Parse("SIZE", Whitelist, "name").Apply(rows).Select(r => r.Name));
    }
}
