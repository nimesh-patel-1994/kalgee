using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Domain.Companies;
using Kalgee.IntegrationTests.Access;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.Companies;

/// <summary>The platform company endpoints as the Super Admin calls them.</summary>
public abstract class CompanyTestBase : AccessTestBase
{
    protected const string Platform = "/v1/platform/companies";
    protected const string LinkPrefix = "http://admin.test/reset-password?token=";

    protected CompanyTestBase(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected static Dictionary<string, object?> CompanyBody(string name, string pan, string stateCode = "24") => new()
    {
        ["name"] = name,
        ["gstin"] = TestCompanies.Gstin(stateCode, pan),
        ["pan"] = pan,
        ["address"] = new { line1 = "12 Sample Road", line2 = "Near Test Circle", city = "Sample City", pincode = "380001" },
        ["contactEmail"] = "Office@Example.test",
        ["contactPhone"] = "+919811111111",
    };

    protected static Task<JsonElement> CreateCompanyAsync(HttpClient platform, string name, string pan) =>
        ExpectAsync(platform.PostAsJsonAsync(Platform, CompanyBody(name, pan)), HttpStatusCode.Created);

    protected static Task<JsonElement> GetCompanyAsync(HttpClient platform, Guid companyId) =>
        ExpectAsync(platform.GetAsync($"{Platform}/{companyId}"), HttpStatusCode.OK);

    protected static Task<HttpResponseMessage> StatusAsync(HttpClient platform, Guid companyId, string action, string reason = "Payment follow-up") =>
        platform.PostAsJsonAsync($"{Platform}/{companyId}/status", new { action, reason });

    protected static Task<HttpResponseMessage> CreateAdminAsync(HttpClient platform, Guid companyId, string email, Guid? roleId = null) =>
        platform.PostAsJsonAsync(
            $"{Platform}/{companyId}/admin",
            new { fullName = "Nila Admin", email, adminRoleId = roleId ?? Domain.Access.AdminRole.FullAccessId });

    /// <summary>The 'login as' token of a new session, and a client that sends it.</summary>
    protected async Task<(HttpClient Client, JsonElement Token)> LoginAsAsync(HttpClient platform, Guid companyId)
    {
        var token = await ExpectAsync(
            platform.PostAsJsonAsync($"{Platform}/{companyId}/impersonation", new { reason = "Support call about stock" }),
            HttpStatusCode.Created);
        return (Bearer(token.GetProperty("accessToken").GetString()!), token);
    }

    protected Task<int> CompanyCountAsync() => InScopeAsync(services => services.GetRequiredService<TestDbContext>().Companies.CountAsync());

    protected Task<Company> CompanyRowAsync(Guid companyId) => InScopeAsync(services =>
        services.GetRequiredService<TestDbContext>().Companies.AsNoTracking().SingleAsync(c => c.Id == companyId));

    /// <summary>The token of the newest emailed link for the address.</summary>
    protected string LinkTokenFor(string email)
    {
        var link = Factory.Emails.Sent.Last(m => m.To == email).Link.ToString();
        Assert.StartsWith(LinkPrefix, link, StringComparison.Ordinal);
        return Uri.UnescapeDataString(link[LinkPrefix.Length..]);
    }

    protected async Task SetPasswordByLinkAsync(string email, string password)
    {
        using var anonymous = Anonymous();
        await ExpectAsync(anonymous.PostAsJsonAsync("/v1/auth/reset", new { token = LinkTokenFor(email), newPassword = password }), HttpStatusCode.NoContent); // secret-scan:ignore (a test variable)
    }
}
