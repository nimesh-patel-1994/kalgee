using System.Net;
using System.Net.Http.Json;

using Kalgee.Application.Common;
using Kalgee.Domain.Users;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Access;

public sealed class StaffTests : AccessTestBase
{
    public StaffTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-048")]
    public async Task Create_InvitesTheUser_WritesAnAuditEntry_AndRefusesSignInBeforeAPasswordIsSet()
    {
        var roleId = await AddRoleAsync(CompanyA, "Clerk", "staff:view");
        using var admin = await AsAsync(AshaId);

        var created = await ExpectAsync(
            admin.PostAsJsonAsync("/v1/staff", new { fullName = "Meera Menon", email = "Meera.Menon@Example.Test", mobile = "9800000042", roleIds = new[] { roleId } }),
            HttpStatusCode.Created);

        var id = created.GetProperty("id").GetGuid();
        Assert.Equal("invited", created.GetProperty("status").GetString());
        Assert.Equal("meera.menon@example.test", created.GetProperty("email").GetString());
        Assert.Equal("+919800000042", created.GetProperty("mobile").GetString());
        Assert.Equal("Clerk", Assert.Single(created.GetProperty("roles").EnumerateArray()).GetProperty("name").GetString());
        var invite = Assert.Single(Factory.Emails.Sent);
        Assert.Equal("meera.menon@example.test", invite.To);
        Assert.Equal(EmailTemplate.Invite, invite.Template);
        var entry = Assert.Single(await AuditRowsAsync(), a => a.EntityId == id && a.Action == "create");
        Assert.Equal(AshaId, entry.ActorUserId);
        Assert.Contains(roleId.ToString(), entry.Changes, StringComparison.Ordinal);
        using (var refused = await LoginResponseAsync("meera.menon@example.test"))
        {
            await AssertProblemAsync(refused, 401, "invalid-credentials");
        }

        var token = Uri.UnescapeDataString(invite.Link.Query["?token=".Length..]);
        using var anonymous = Anonymous();
        await ExpectAsync(anonymous.PostAsJsonAsync("/v1/auth/reset", new { token, newPassword = NewPhrase }), HttpStatusCode.NoContent); // secret-scan:ignore (reads the link of a captured test email)
        await SignInAsync("meera.menon@example.test", NewPhrase);

        await ExpectProblemAsync(CreateStaffAsync(admin, "meera.menon@example.test", roleId), 409, "email-taken");
        var list = await ExpectAsync(admin.GetAsync($"/v1/staff?q=meera&status=active&roleId={roleId}&sort=-fullName"), HttpStatusCode.OK);
        Assert.Equal(id, Assert.Single(list.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        await ExpectProblemAsync(admin.GetAsync("/v1/staff?status=gone"), 400, "validation-failed");
        await ExpectProblemAsync(admin.PostAsJsonAsync("/v1/staff", new { fullName = "No Role", email = "no.role@example.test", roleIds = Array.Empty<Guid>() }), 400, "validation-failed");
    }

    [Fact]
    [Trait("Scenario", "BE-T-048")]
    public async Task Create_WithTheSameIdempotencyKey_CreatesOneUser()
    {
        var roleId = await AddRoleAsync(CompanyA, "Clerk", "staff:view");
        using var admin = await AsAsync(AshaId);
        admin.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());

        var first = await ExpectAsync(CreateStaffAsync(admin, "once@example.test", roleId), HttpStatusCode.Created);
        var second = await ExpectAsync(CreateStaffAsync(admin, "once@example.test", roleId), HttpStatusCode.Created);

        Assert.Equal(first.GetProperty("id").GetGuid(), second.GetProperty("id").GetGuid());
        Assert.Single(Factory.Emails.Sent);
    }

    [Fact]
    [Trait("Scenario", "BE-T-049")]
    public async Task Deactivate_EndsEverySessionAndRefusesSignIn_ActivateRestores()
    {
        var staffId = await AddStaffAsync(CompanyA, "Tara Two", await AddRoleAsync(CompanyA, "Clerk", "staff:view"));
        const string email = "tara.two@example.test";
        var laptop = await SignInAsync(email);
        var phone = await SignInAsync(email, mobile: true, deviceName: "Phone");
        using var admin = await AsAsync(AshaId);
        var staff = await ExpectAsync(admin.GetAsync($"/v1/staff/{staffId}"), HttpStatusCode.OK);
        var version = staff.GetProperty("version").GetInt64();
        await ExpectProblemAsync(admin.PostAsJsonAsync($"/v1/staff/{staffId}/deactivate", new { version = version + 1 }), 409, "conflict-version");

        var after = await ExpectAsync(admin.PostAsJsonAsync($"/v1/staff/{staffId}/deactivate", new { version }), HttpStatusCode.OK);

        Assert.Equal("inactive", after.GetProperty("status").GetString());
        Assert.Equal(0, await ActiveSessionCountAsync(staffId));
        foreach (var session in new[] { laptop, phone })
        {
            using var call = await SendAsAsync(session, HttpMethod.Get, "/v1/me");
            await AssertProblemAsync(call, 401, "session-expired");
            using var refresh = await RefreshAsync(session);
            Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        }

        using (var refused = await LoginResponseAsync(email))
        {
            await AssertProblemAsync(refused, 403, "account-inactive");
        }

        // The refused sign-in wrote the user row, so the version is read again.
        after = await ExpectAsync(admin.GetAsync($"/v1/staff/{staffId}"), HttpStatusCode.OK);
        var restored = await ExpectAsync(
            admin.PostAsJsonAsync($"/v1/staff/{staffId}/activate", new { version = after.GetProperty("version").GetInt64() }),
            HttpStatusCode.OK);
        Assert.Equal("active", restored.GetProperty("status").GetString());
        await SignInAsync(email);
        var actions = (await AuditRowsAsync()).Where(a => a.EntityId == staffId && a.ActorUserId == AshaId).Select(a => a.Action);
        Assert.Equal(["deactivate", "activate"], actions);
    }

    [Fact]
    [Trait("Scenario", "BE-T-049")]
    public async Task Activate_ADeactivatedInvitedUser_IsInvitedAgainWithANewLink()
    {
        var roleId = await AddRoleAsync(CompanyA, "Clerk", "staff:view");
        using var admin = await AsAsync(AshaId);
        var created = await ExpectAsync(CreateStaffAsync(admin, "later@example.test", roleId), HttpStatusCode.Created);
        var id = created.GetProperty("id").GetGuid();
        var off = await ExpectAsync(
            admin.PostAsJsonAsync($"/v1/staff/{id}/deactivate", new { version = created.GetProperty("version").GetInt64() }),
            HttpStatusCode.OK);

        var on = await ExpectAsync(admin.PostAsJsonAsync($"/v1/staff/{id}/activate", new { version = off.GetProperty("version").GetInt64() }), HttpStatusCode.OK);

        Assert.Equal("invited", on.GetProperty("status").GetString());
        Assert.Equal(2, Factory.Emails.Sent.Count);
        var changed = await ExpectAsync(
            admin.PatchAsJsonAsync($"/v1/staff/{id}", new { email = "moved@example.test", version = on.GetProperty("version").GetInt64() }),
            HttpStatusCode.OK);
        Assert.Equal("moved@example.test", changed.GetProperty("email").GetString());
        Assert.Equal("moved@example.test", Factory.Emails.Sent[^1].To);
        using var anonymous = Anonymous();
        var oldToken = Uri.UnescapeDataString(Factory.Emails.Sent[1].Link.Query["?token=".Length..]);
        await ExpectProblemAsync(anonymous.PostAsJsonAsync("/v1/auth/reset", new { token = oldToken, newPassword = NewPhrase }), 400, "invalid-reset-token"); // secret-scan:ignore (reads the link of a captured test email)
    }

    [Fact]
    [Trait("Scenario", "BE-T-050")]
    public async Task CompanyAdmin_CannotDeactivateOrChangeThemselves_NorAssignAnotherCompanysRole()
    {
        var own = await AddRoleAsync(CompanyA, "Own", "staff:view");
        var foreign = await AddRoleAsync(CompanyB, "Foreign", "staff:view");
        var staffId = await AddStaffAsync(CompanyA, "Ravi Roles", own);
        using var admin = await AsAsync(AshaId);
        var version = (await UserRowAsync(staffId)).Version;
        var ownVersion = (await UserRowAsync(AshaId)).Version;

        await ExpectProblemAsync(admin.PostAsJsonAsync($"/v1/staff/{AshaId}/deactivate", new { version = ownVersion }), 422, "cannot-manage-self");
        await ExpectProblemAsync(admin.PatchAsJsonAsync($"/v1/staff/{AshaId}", new { roleIds = new[] { own }, version = ownVersion }), 422, "cannot-manage-self");
        await ExpectProblemAsync(CreateStaffAsync(admin, "cross@example.test", foreign), 404, "not-found");
        await ExpectProblemAsync(admin.PatchAsJsonAsync($"/v1/staff/{staffId}", new { roleIds = new[] { own, foreign }, version }), 404, "not-found");

        Assert.Equal(UserStatus.Active, (await UserRowAsync(AshaId)).Status);
        var staff = await ExpectAsync(admin.GetAsync($"/v1/staff/{staffId}"), HttpStatusCode.OK);
        Assert.Equal(own, Assert.Single(staff.GetProperty("roles").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Empty(Factory.Emails.Sent);
    }

    [Fact]
    [Trait("Scenario", "BE-013")]
    public async Task OtherCompanysStaffRolesAndPhotos_AreNotFound()
    {
        var foreignRole = await AddRoleAsync(CompanyB, "Foreign", "staff:view");
        using var otherAdmin = await AsAsync(ChitraId);
        var foreignPhoto = await UploadAsync(otherAdmin);
        var own = await AddRoleAsync(CompanyA, "Own", "staff:view");
        using var admin = await AsAsync(AshaId);
        var bharatVersion = (await UserRowAsync(BharatId)).Version;

        await ExpectProblemAsync(admin.GetAsync($"/v1/staff/{BharatId}"), 404, "not-found");
        await ExpectProblemAsync(admin.PatchAsJsonAsync($"/v1/staff/{BharatId}", new { fullName = "Taken", version = bharatVersion }), 404, "not-found");
        await ExpectProblemAsync(admin.PostAsJsonAsync($"/v1/staff/{BharatId}/deactivate", new { version = bharatVersion }), 404, "not-found");
        await ExpectProblemAsync(admin.PostAsJsonAsync($"/v1/staff/{BharatId}/activate", new { version = bharatVersion }), 404, "not-found");
        await ExpectProblemAsync(admin.GetAsync($"/v1/roles/{foreignRole}"), 404, "not-found");
        await ExpectProblemAsync(admin.PutAsJsonAsync($"/v1/roles/{foreignRole}", new { name = "Mine now", permissions = Array.Empty<object>(), version = 1 }), 404, "not-found");
        await ExpectProblemAsync(admin.DeleteAsync($"/v1/roles/{foreignRole}"), 404, "not-found");
        await ExpectProblemAsync(admin.PostAsJsonAsync("/v1/staff", new { fullName = "P", email = "photo@example.test", roleIds = new[] { own }, photoFileId = foreignPhoto }), 404, "not-found");

        var staff = await ExpectAsync(admin.GetAsync("/v1/staff?pageSize=100"), HttpStatusCode.OK);
        Assert.Equal(0, staff.GetProperty("totalCount").GetInt32());
        var roles = await ExpectAsync(admin.GetAsync("/v1/roles"), HttpStatusCode.OK);
        Assert.Equal(own, Assert.Single(roles.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        var filtered = await ExpectAsync(admin.GetAsync($"/v1/staff?roleId={foreignRole}"), HttpStatusCode.OK);
        Assert.Equal(0, filtered.GetProperty("totalCount").GetInt32());
        // The same name is free in another company.
        await ExpectAsync(admin.PostAsJsonAsync("/v1/roles", new { name = "Foreign", permissions = Array.Empty<object>() }), HttpStatusCode.Created);
        Assert.Equal("Bharat Staff", (await UserRowAsync(BharatId)).FullName);
    }
}
