using System.Net;

using Kalgee.Application.Common.Errors;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.IntegrationTests.Tenancy;

public sealed class TenantIsolationTests : ApiTestBase
{
    public TenantIsolationTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    private async Task SeedAsync()
    {
        await using (var a = Factory.CreateDbContext(CompanyA, UserA))
        {
            a.Widgets.AddRange(new Widget("a-1"), new Widget("a-2"));
            await a.SaveChangesAsync();
        }

        await using var b = Factory.CreateDbContext(CompanyB, UserA);
        b.Widgets.AddRange(new Widget("b-1"), new Widget("b-2"), new Widget("b-3"));
        await b.SaveChangesAsync();
    }

    [Fact]
    [Trait("Scenario", "BE-T-005")]
    public async Task Query_AsCompanyA_ReturnsNoCompanyBRows()
    {
        await SeedAsync();

        await using var asA = Factory.CreateDbContext(CompanyA);
        var names = await asA.Widgets.AsNoTracking().Select(w => w.Name).OrderBy(n => n).ToListAsync();

        Assert.Equal(["a-1", "a-2"], names);
        await using var asB = Factory.CreateDbContext(CompanyB);
        Assert.Equal(3, await asB.Widgets.CountAsync());
    }

    [Fact]
    [Trait("Scenario", "BE-T-005")]
    public async Task Get_ListAsCompanyA_ReturnsNoCompanyBRows()
    {
        await SeedAsync();
        using var client = ClientFor(UserA, CompanyA);

        var body = await ReadJsonAsync(await client.GetAsync("/v1/test-widgets?pageSize=100"));

        Assert.Equal(2, body.GetProperty("totalCount").GetInt64());
        Assert.All(body.GetProperty("items").EnumerateArray(), i => Assert.StartsWith("a-", i.GetProperty("name").GetString(), StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Scenario", "BE-T-006")]
    public async Task Save_ModifyingCompanyBRowAsCompanyA_ThrowsAndChangesNothing()
    {
        await SeedAsync();
        await using var asA = Factory.CreateDbContext(CompanyA);
        var foreign = await asA.Widgets.IgnoreQueryFilters().FirstAsync(w => w.Name == "b-1");
        foreign.Name = "hijacked";

        await Assert.ThrowsAsync<CrossTenantWriteException>(() => asA.SaveChangesAsync());

        await using var asB = Factory.CreateDbContext(CompanyB);
        Assert.Equal("b-1", (await asB.Widgets.AsNoTracking().SingleAsync(w => w.Name == "b-1")).Name);
    }

    [Fact]
    [Trait("Scenario", "BE-T-006")]
    public async Task Save_DeletingCompanyBRowAsCompanyA_ThrowsAndChangesNothing()
    {
        await SeedAsync();
        await using var asA = Factory.CreateDbContext(CompanyA);
        asA.Widgets.Remove(await asA.Widgets.IgnoreQueryFilters().FirstAsync(w => w.Name == "b-2"));

        await Assert.ThrowsAsync<CrossTenantWriteException>(() => asA.SaveChangesAsync());

        await using var asB = Factory.CreateDbContext(CompanyB);
        Assert.Equal(3, await asB.Widgets.CountAsync());
    }

    [Fact]
    [Trait("Scenario", "BE-T-007")]
    public async Task Save_AddedRowCarryingCompanyB_IsStoredForTheCurrentTenant()
    {
        await using (var asA = Factory.CreateDbContext(CompanyA, UserA))
        {
            asA.Widgets.Add(new Widget("sneaky") { CompanyId = CompanyB });
            await asA.SaveChangesAsync();
        }

        await using var asB = Factory.CreateDbContext(CompanyB);
        Assert.Empty(await asB.Widgets.ToListAsync());
        await using var asA2 = Factory.CreateDbContext(CompanyA);
        Assert.Equal("sneaky", (await asA2.Widgets.SingleAsync()).Name);
    }

    [Fact]
    [Trait("Scenario", "BE-T-008")]
    public async Task Query_WithNoTenant_ThrowsInsteadOfReturningRows()
    {
        await SeedAsync();
        await using var noTenant = Factory.CreateDbContext(null);

        await Assert.ThrowsAsync<TenantContextMissingException>(() => noTenant.Widgets.ToListAsync());
    }

    [Fact]
    [Trait("Scenario", "BE-T-008")]
    public async Task Get_AnonymousListOfTenantTable_Returns500ProblemNotData()
    {
        await SeedAsync();
        using var anonymous = ClientFor(null, null);

        var response = await anonymous.GetAsync("/v1/test-widgets");

        await AssertProblemAsync(response, 500, "internal-error");
        Assert.DoesNotContain("a-1", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
    }
}
