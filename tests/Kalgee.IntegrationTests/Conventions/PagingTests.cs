using System.Net;

using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Conventions;

public sealed class PagingTests : ApiTestBase
{
    public PagingTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await using var db = Factory.CreateDbContext(CompanyA, UserA);
        for (var i = 1; i <= 30; i++)
        {
            db.Widgets.Add(new Widget($"w-{i:00}"));
            await db.SaveChangesAsync();
            Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddMinutes(1);
        }

    }

    [Fact]
    [Trait("Scenario", "BE-T-013")]
    public async Task Get_ListWithoutPagingParameters_ReturnsBoundedFirstPageWithPagingFields()
    {
        using var client = ClientFor(UserA, CompanyA);

        var body = await ReadJsonAsync(await client.GetAsync("/v1/test-widgets"));

        Assert.Equal(1, body.GetProperty("page").GetInt32());
        Assert.Equal(25, body.GetProperty("pageSize").GetInt32());
        Assert.Equal(30, body.GetProperty("totalCount").GetInt64());
        Assert.True(body.GetProperty("hasNextPage").GetBoolean());
        Assert.Equal(25, body.GetProperty("items").GetArrayLength());
    }

    [Fact]
    [Trait("Scenario", "BE-T-013")]
    public async Task Get_SecondPage_ReturnsTheRestWithoutNextPage()
    {
        using var client = ClientFor(UserA, CompanyA);

        var body = await ReadJsonAsync(await client.GetAsync("/v1/test-widgets?page=2"));

        Assert.Equal(5, body.GetProperty("items").GetArrayLength());
        Assert.False(body.GetProperty("hasNextPage").GetBoolean());
    }

    [Theory]
    [Trait("Scenario", "BE-T-014")]
    [InlineData("pageSize=101", "pageSize")]
    [InlineData("page=0", "page")]
    public async Task Get_PagingOutOfRange_Returns400(string query, string field)
    {
        using var client = ClientFor(UserA, CompanyA);

        var response = await client.GetAsync($"/v1/test-widgets?{query}");

        await AssertProblemAsync(response, 400, "validation-failed");
        Assert.True((await ReadJsonAsync(response)).GetProperty("errors").TryGetProperty(field, out _));
    }

    [Fact]
    [Trait("Scenario", "BE-T-015")]
    public async Task Get_SortFieldNotWhitelisted_Returns400()
    {
        using var client = ClientFor(UserA, CompanyA);

        var response = await client.GetAsync("/v1/test-widgets?sort=companyId");

        await AssertProblemAsync(response, 400, "validation-failed");
    }

    [Theory]
    [Trait("Scenario", "BE-T-015")]
    [InlineData("-name", "w-30")]
    [InlineData("name", "w-01")]
    [InlineData("-createdAt", "w-30")]
    [InlineData("createdAt", "w-01")]
    public async Task Get_WhitelistedSort_OrdersTheFirstItem(string sort, string expectedFirst)
    {
        using var client = ClientFor(UserA, CompanyA);

        var response = await client.GetAsync($"/v1/test-widgets?sort={sort}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(expectedFirst, (await ReadJsonAsync(response)).GetProperty("items")[0].GetProperty("name").GetString());
    }
}
