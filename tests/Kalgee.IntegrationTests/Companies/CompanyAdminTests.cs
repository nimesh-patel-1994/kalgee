using System.Net;
using System.Net.Http.Json;

using Kalgee.Application.Common;
using Kalgee.Domain.Users;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.Companies;

/// <summary>The single Company Admin (BE-017).</summary>
public sealed class CompanyAdminTests : CompanyTestBase
{
    private const string Email = "nila.admin@example.test";

    public CompanyAdminTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    /// <summary>The end-to-end path of the batch: create a company and its Admin, then sign in as the Admin.</summary>
    [Fact]
    [Trait("Scenario", "BE-017")]
    public async Task NewCompanyAndAdmin_TheAdminSetsAPasswordAndSignsIn()
    {
        using var platform = await AsAsync(SuperAdminId);
        var companyId = (await CreateCompanyAsync(platform, "Nila Foods", "NILAF1234N")).GetProperty("id").GetGuid();
        await ExpectProblemAsync(platform.GetAsync($"{Platform}/{companyId}/admin"), 404, "not-found");

        var admin = await ExpectAsync(CreateAdminAsync(platform, companyId, Email), HttpStatusCode.Created);

        Assert.Equal("invited", admin.GetProperty("status").GetString());
        Assert.Equal(companyId, admin.GetProperty("companyId").GetGuid());
        Assert.Equal(Domain.Access.AdminRole.FullAccessName, admin.GetProperty("adminRoleName").GetString());
        Assert.True((await GetCompanyAsync(platform, companyId)).GetProperty("hasAdmin").GetBoolean());
        await SetPasswordByLinkAsync(Email, NewPhrase);
        var session = await SignInAsync(Email, NewPhrase);
        var me = await ExpectAsync(SendAsAsync(session, HttpMethod.Get, "/v1/me"), HttpStatusCode.OK);
        Assert.Equal("company_admin", me.GetProperty("roleKind").GetString());
        Assert.Equal(companyId, me.GetProperty("company").GetProperty("id").GetGuid());
        await ExpectAsync(SendAsAsync(session, HttpMethod.Get, "/v1/staff"), HttpStatusCode.OK);

        var row = Assert.Single(await AuditRowsAsync(), a => a.EntityId == admin.GetProperty("id").GetGuid() && a.Action == "create");
        Assert.Equal((SuperAdminId, companyId), (row.ActorUserId!.Value, row.CompanyId!.Value));
    }

    [Fact]
    [Trait("Scenario", "BE-T-066")]
    public async Task Create_ASecondAdmin_IsRefused()
    {
        using var platform = await AsAsync(SuperAdminId);

        await ExpectProblemAsync(CreateAdminAsync(platform, CompanyA, Email), 409, "company-admin-exists");

        await ExpectProblemAsync(CreateAdminAsync(platform, Guid.NewGuid(), Email), 404, "not-found");
    }

    [Theory]
    [Trait("Scenario", "BE-T-066")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Create_Concurrently_MakesExactlyOneAdmin(bool sameEmail)
    {
        using var platform = await AsAsync(SuperAdminId);
        var companyId = (await CreateCompanyAsync(platform, "Race Foods", "RACEF1234R")).GetProperty("id").GetGuid();

        var answers = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(i => CreateAdminAsync(platform, companyId, sameEmail ? Email : $"admin{i}@example.test")));

        Assert.Single(answers, a => a.StatusCode == HttpStatusCode.Created);
        foreach (var refused in answers.Where(a => a.StatusCode != HttpStatusCode.Created))
        {
            await AssertProblemAsync(refused, 409, "company-admin-exists");
        }

        Assert.Equal(1, await InScopeAsync(services => services.GetRequiredService<TestDbContext>().Users.IgnoreQueryFilters()
            .CountAsync(u => u.CompanyId == companyId && u.RoleKind == RoleKind.CompanyAdmin)));
    }

    [Fact]
    [Trait("Scenario", "BE-017")]
    public async Task Create_WithATakenEmailOrUnknownRole_IsRefused()
    {
        using var platform = await AsAsync(SuperAdminId);
        var companyId = (await CreateCompanyAsync(platform, "Role Foods", "ROLEF1234R")).GetProperty("id").GetGuid();

        await ExpectProblemAsync(CreateAdminAsync(platform, companyId, EmailA), 409, "email-taken");
        await ExpectProblemAsync(CreateAdminAsync(platform, companyId, Email, Guid.NewGuid()), 404, "not-found");
        await ExpectProblemAsync(platform.PostAsJsonAsync($"{Platform}/{companyId}/admin", new { fullName = "x" }), 400, "validation-failed");
        await ExpectProblemAsync(platform.GetAsync($"{Platform}/{companyId}/admin"), 404, "not-found");
    }

    [Fact]
    [Trait("Scenario", "BE-017")]
    public async Task Update_ChangesContactAndRole_AndTheRoleAppliesAtOnce()
    {
        using var platform = await AsAsync(SuperAdminId);
        using var admin = await AsAsync(AshaId);
        await ExpectAsync(admin.GetAsync("/v1/staff"), HttpStatusCode.OK);
        var none = await ExpectAsync(
            platform.PostAsJsonAsync("/v1/platform/admin-roles", new { name = "Nothing", permissions = Array.Empty<object>() }), HttpStatusCode.Created);
        var current = await ExpectAsync(platform.GetAsync($"{Platform}/{CompanyA}/admin"), HttpStatusCode.OK);
        var version = current.GetProperty("version").GetInt64();

        var updated = await ExpectAsync(
            platform.PatchAsJsonAsync($"{Platform}/{CompanyA}/admin", new { version, fullName = "Asha Rao", mobile = (string?)null, adminRoleId = none.GetProperty("id").GetGuid() }),
            HttpStatusCode.OK);

        Assert.Equal("Asha Rao", updated.GetProperty("fullName").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, updated.GetProperty("mobile").ValueKind);
        Assert.Equal("Nothing", updated.GetProperty("adminRoleName").GetString());
        await ExpectProblemAsync(admin.GetAsync("/v1/staff"), 403, "forbidden");
        await ExpectProblemAsync(platform.PatchAsJsonAsync($"{Platform}/{CompanyA}/admin", new { version }), 409, "conflict-version");
        var next = updated.GetProperty("version").GetInt64();
        await ExpectProblemAsync(platform.PatchAsJsonAsync($"{Platform}/{CompanyA}/admin", new { version = next, email = EmailB }), 409, "email-taken");
        await ExpectProblemAsync(platform.PatchAsJsonAsync($"{Platform}/{CompanyA}/admin", new { version = next, adminRoleId = Guid.NewGuid() }), 404, "not-found");
    }

    [Fact]
    [Trait("Scenario", "BE-017")]
    public async Task Update_OfAnInvitedAdminsEmail_ReplacesTheInvite()
    {
        using var platform = await AsAsync(SuperAdminId);
        var companyId = (await CreateCompanyAsync(platform, "Mail Foods", "MAILF1234M")).GetProperty("id").GetGuid();
        var created = await ExpectAsync(CreateAdminAsync(platform, companyId, Email), HttpStatusCode.Created);
        var oldToken = LinkTokenFor(Email);

        await ExpectAsync(
            platform.PatchAsJsonAsync($"{Platform}/{companyId}/admin", new { version = created.GetProperty("version").GetInt64(), email = "new.nila@example.test" }),
            HttpStatusCode.OK);

        using var anonymous = Anonymous();
        await ExpectProblemAsync(anonymous.PostAsJsonAsync("/v1/auth/reset", new { token = oldToken, newPassword = NewPhrase }), 400, "invalid-reset-token"); // secret-scan:ignore (a test variable)
        await SetPasswordByLinkAsync("new.nila@example.test", NewPhrase);
    }

    [Fact]
    [Trait("Scenario", "BE-T-067")]
    public async Task ResetCredentials_RefusesTheOldPasswordAtOnce_EndsSessionsAndEmailsALink()
    {
        using var platform = await AsAsync(SuperAdminId);
        var session = await SignInAsync(EmailA);
        var mails = Factory.Emails.Sent.Count;

        await ExpectAsync(platform.PostAsync($"{Platform}/{CompanyA}/admin/reset-credentials", null), HttpStatusCode.Accepted);

        await ExpectProblemAsync(LoginResponseAsync(EmailA), 401, "invalid-credentials");
        Assert.Equal(0, await ActiveSessionCountAsync(AshaId));
        await ExpectProblemAsync(SendAsAsync(session, HttpMethod.Get, "/v1/me"), 401, "session-expired");
        var mail = Assert.Single(Factory.Emails.Sent.Skip(mails));
        Assert.Equal((EmailA, EmailTemplate.PasswordReset), (mail.To, mail.Template));
        await SetPasswordByLinkAsync(EmailA, NewPhrase);
        await SignInAsync(EmailA, NewPhrase);
        var rows = await AuditRowsAsync();
        var reset = Assert.Single(rows, a => a.Action == "credentials-reset");
        Assert.Equal((SuperAdminId, CompanyA, AshaId), (reset.ActorUserId!.Value, reset.CompanyId!.Value, reset.EntityId!.Value));
        Assert.DoesNotContain(rows, a => a.Changes?.Contains("argon2", StringComparison.OrdinalIgnoreCase) == true);
    }

    [Fact]
    [Trait("Scenario", "BE-T-067")]
    public async Task ResetCredentials_OfAnInvitedAdmin_SendsANewInvite_AndNeedsAnAdmin()
    {
        using var platform = await AsAsync(SuperAdminId);
        var companyId = (await CreateCompanyAsync(platform, "Invite Foods", "INVIT1234I")).GetProperty("id").GetGuid();
        await ExpectProblemAsync(platform.PostAsync($"{Platform}/{companyId}/admin/reset-credentials", null), 404, "not-found");
        await ExpectAsync(CreateAdminAsync(platform, companyId, Email), HttpStatusCode.Created);

        await ExpectAsync(platform.PostAsync($"{Platform}/{companyId}/admin/reset-credentials", null), HttpStatusCode.Accepted);

        Assert.Equal(EmailTemplate.Invite, Factory.Emails.Sent[^1].Template);
        await SetPasswordByLinkAsync(Email, NewPhrase);
        await SignInAsync(Email, NewPhrase);
    }
}
