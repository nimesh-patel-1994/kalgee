using System.Net;
using System.Net.Http.Json;

using Kalgee.Domain.Users;
using Kalgee.IntegrationTests.Companies;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.Platform;

/// <summary>An offboarding or a deletion ends the 'login as' sessions of that company (TS-006, TS-011 step 8).</summary>
[Trait("Batch", "WB-1.2.4")]
public sealed class OffboardingLoginAsTests : CompanyTestBase
{
    public OffboardingLoginAsTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-089")]
    public async Task ALoginAsSessionOpenedBeforeTheOffboarding_CanNoLongerWrite()
    {
        var platform = await AsAsync(SuperAdminId);
        var (inA, _) = await LoginAsAsync(platform, CompanyA);
        var (inB, _) = await LoginAsAsync(platform, CompanyB);
        await ExpectAsync(CreateRoleAsync(inA, "Before"), HttpStatusCode.Created);
        var name = (await GetCompanyAsync(platform, CompanyA)).GetProperty("name").GetString();

        await ExpectAsync(
            platform.PostAsJsonAsync($"{Platform}/{CompanyA}/offboarding", new { confirmName = name, reason = "Leaving", retentionDays = 30 }),
            HttpStatusCode.Created);

        using var refused = await CreateRoleAsync(inA, "After");
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        var session = await InScopeAsync(services => services.GetRequiredService<TestDbContext>().UserSessions.AsNoTracking()
            .SingleAsync(s => s.ImpersonatedCompanyId == CompanyA));
        Assert.Equal(UserSession.ReasonCompanySuspended, session.RevokeReason);
        // The Super Admin's own session and a 'login as' of another company go on.
        await ExpectAsync(platform.GetAsync($"{Platform}/{CompanyA}"), HttpStatusCode.OK);
        await ExpectAsync(CreateRoleAsync(inB, "Other company"), HttpStatusCode.Created);
    }

    [Fact]
    public async Task DeletingACompany_EndsItsOpenLoginAsSession()
    {
        var platform = await AsAsync(SuperAdminId);
        var (inA, _) = await LoginAsAsync(platform, CompanyA);
        var (inB, _) = await LoginAsAsync(platform, CompanyB);
        await ExpectAsync(CreateRoleAsync(inA, "Before"), HttpStatusCode.Created);

        await ExpectAsync(platform.DeleteAsync($"{Platform}/{CompanyA}"), HttpStatusCode.NoContent);

        using var refused = await CreateRoleAsync(inA, "After");
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        var session = await InScopeAsync(services => services.GetRequiredService<TestDbContext>().UserSessions.AsNoTracking()
            .SingleAsync(s => s.ImpersonatedCompanyId == CompanyA));
        Assert.Equal(UserSession.ReasonCompanyDeleted, session.RevokeReason);
        await ExpectAsync(CreateRoleAsync(inB, "Other company"), HttpStatusCode.Created);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALoginAsSessionTheRevocationMissed_IsRefused(bool deleted)
    {
        var platform = await AsAsync(SuperAdminId);
        var (inA, _) = await LoginAsAsync(platform, CompanyA);
        if (deleted)
        {
            await ExpectAsync(platform.DeleteAsync($"{Platform}/{CompanyA}"), HttpStatusCode.NoContent);
        }
        else
        {
            var name = (await GetCompanyAsync(platform, CompanyA)).GetProperty("name").GetString();
            await ExpectAsync(
                platform.PostAsJsonAsync($"{Platform}/{CompanyA}/offboarding", new { confirmName = name, reason = "Leaving", retentionDays = 30 }),
                HttpStatusCode.Created);
        }

        // As if the session had been inserted after the sessions were ended; it has made no request yet, so nothing is cached.
        var restored = await InScopeAsync(services => services.GetRequiredService<TestDbContext>().UserSessions
            .Where(s => s.ImpersonatedCompanyId == CompanyA)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, (DateTimeOffset?)null).SetProperty(x => x.RevokeReason, (string?)null)));
        Assert.Equal(1, restored);

        using var refused = await CreateRoleAsync(inA, "After");
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
    }

    private static Task<HttpResponseMessage> CreateRoleAsync(HttpClient client, string name) =>
        client.PostAsJsonAsync("/v1/roles", new { name, permissions = Permissions("staff:view") });
}
