using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.DevSeed;
using Kalgee.IntegrationTests.Access;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.DemoData;

/// <summary>The demo data tool (BE-020): it works on a local development database and refuses everything else.</summary>
public sealed class DevSeedTests : AccessTestBase
{
    public DevSeedTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Theory]
    [Trait("Scenario", "BE-020")]
    [InlineData("Production", "Host=localhost;Database=kalgee_dev")]
    [InlineData("Staging", "Host=127.0.0.1;Database=kalgee_dev")]
    [InlineData("Development", null)]
    [InlineData("Development", "Database=kalgee_dev")]
    [InlineData("Development", "Host=db.example.test;Database=kalgee_dev")]
    [InlineData("Development", "Server=10.0.0.5;Database=kalgee_dev")]
    [InlineData("Development", "Host=localhost,db.example.test;Database=kalgee_dev")]
    [InlineData("Development", "Host=localhost.example.test;Database=kalgee_dev")]
    [InlineData("Development", "not a connection string")]
    public void Guard_RefusesOtherEnvironmentsAndRemoteHosts(string environment, string? connectionString) =>
        Assert.NotNull(DevSeedGuard.Refusal(environment, connectionString));

    [Theory]
    [Trait("Scenario", "BE-020")]
    [InlineData("Host=localhost;Database=kalgee_dev")]
    [InlineData("Server=127.0.0.1;Port=5433;Database=kalgee_dev")]
    [InlineData("Host=::1;Database=kalgee_dev")]
    public void Guard_AllowsALocalDevelopmentDatabase(string connectionString) =>
        Assert.Null(DevSeedGuard.Refusal("Development", connectionString));

    [Theory]
    [Trait("Scenario", "BE-020")]
    [InlineData("Production", Phrase)]
    [InlineData("Development", "")]
    [InlineData("Development", "short")]
    public async Task Run_WithoutDevelopmentOrAGoodPassword_WritesNothing(string environment, string password)
    {
        var companies = await CompanyCountAsync();

        var (exitCode, output) = await RunAsync(environment, password);

        Assert.Equal(1, exitCode);
        Assert.StartsWith("Nothing seeded.", output, StringComparison.Ordinal);
        Assert.Equal(companies, await CompanyCountAsync());
    }

    [Fact]
    [Trait("Scenario", "BE-020")]
    public async Task Run_CreatesTwoCompaniesWhoseAdminAndStaffCanSignIn_AndASecondRunAddsNothing()
    {
        var companies = await CompanyCountAsync();

        var (exitCode, output) = await RunAsync("Development", Phrase);

        Assert.True(exitCode == 0, output);
        Assert.DoesNotContain(Phrase, output, StringComparison.Ordinal);
        Assert.Equal(companies + 2, await CompanyCountAsync());
        foreach (var demo in DemoSeeder.Companies)
        {
            var admin = await SignInAsync(demo.AdminEmail);
            Assert.Equal(demo.Name, admin.GetProperty("user").GetProperty("company").GetProperty("name").GetString());
            var staff = await SignInAsync(demo.StaffEmail);
            using var client = Bearer(staff.GetProperty("accessToken").GetString()!);
            var list = await ExpectAsync(client.GetAsync("/v1/staff"), HttpStatusCode.OK);
            Assert.Equal(demo.StaffEmail, Assert.Single(list.GetProperty("items").EnumerateArray()).GetProperty("email").GetString());
        }

        var (again, second) = await RunAsync("Development", Phrase);

        Assert.True(again == 0, second);
        Assert.Contains("already there", second, StringComparison.Ordinal);
        Assert.Equal(companies + 2, await CompanyCountAsync());
    }

    private async Task<(int ExitCode, string Output)> RunAsync(string environment, string password)
    {
        await using var output = new StringWriter();
        var exitCode = await DevSeedApp.RunAsync(
            ["--environment", environment, "--ConnectionStrings:Default", Factory.ConnectionString, "--DevSeed:Password", password],
            output);
        return (exitCode, output.ToString());
    }

    private Task<int> CompanyCountAsync() => InScopeAsync(services => services.GetRequiredService<TestDbContext>().Companies.CountAsync());

    private async Task<JsonElement> SignInAsync(string email)
    {
        using var client = Anonymous();
        return await ExpectAsync(
            client.PostAsJsonAsync("/v1/auth/login", new { identifier = email, password = Phrase, clientType = "mobile", device = new { name = "Test phone", platform = "android" } }), // secret-scan:ignore (a test variable)
            HttpStatusCode.OK);
    }
}
