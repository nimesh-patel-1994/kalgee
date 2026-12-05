using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Domain.Access;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Kalgee.IntegrationTests.Companies;

/// <summary>'Login as' and the usage overview (BE-018).</summary>
public sealed class ImpersonationTests : CompanyTestBase
{
    public ImpersonationTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    /// <summary>Walking every platform route as a company takes more requests than one burst allows.</summary>
    protected override void Configure(ApiFactory factory) => factory.Settings["CompanyRateLimit:Burst"] = "10000";

    [Fact]
    [Trait("Scenario", "BE-T-068")]
    public async Task ChangeWhileActingAsACompany_IsAuditedWithTheSuperAdminAndTheCompany()
    {
        using var platform = await AsAsync(SuperAdminId);
        var staffId = await AddStaffAsync(CompanyA, "Meera Staff", await AddRoleAsync(CompanyA, "Viewer", "staff:view"));
        var (client, token) = await LoginAsAsync(platform, CompanyA);
        using var acting = client;
        Assert.Equal(CompanyA, token.GetProperty("companyId").GetGuid());
        Assert.Equal("Alpha Foods", token.GetProperty("companyName").GetString());

        var me = await ExpectAsync(acting.GetAsync("/v1/me"), HttpStatusCode.OK);
        Assert.Equal("super_admin", me.GetProperty("roleKind").GetString());
        Assert.Equal(CompanyA, me.GetProperty("company").GetProperty("id").GetGuid());
        var impersonation = me.GetProperty("impersonation");
        Assert.Equal(CompanyA, impersonation.GetProperty("companyId").GetGuid());
        Assert.Equal("Alpha Foods", impersonation.GetProperty("companyName").GetString());
        Assert.Equal(token.GetProperty("expiresAt").GetDateTimeOffset(), impersonation.GetProperty("expiresAt").GetDateTimeOffset(), TimeSpan.FromMilliseconds(1));
        var permissions = await ExpectAsync(acting.GetAsync("/v1/me/permissions"), HttpStatusCode.OK);
        Assert.True(permissions.GetProperty("impersonating").GetBoolean());
        Assert.NotEmpty(permissions.GetProperty("permissions").EnumerateArray());

        var staff = await ExpectAsync(acting.GetAsync($"/v1/staff/{staffId}"), HttpStatusCode.OK);
        await ExpectAsync(
            acting.PatchAsJsonAsync($"/v1/staff/{staffId}", new { version = staff.GetProperty("version").GetInt64(), fullName = "Meera Shah" }),
            HttpStatusCode.OK);

        var rows = await AuditRowsAsync();
        var edit = Assert.Single(rows, a => a.EntityId == staffId && a.Action == "update" && a.ActorUserId is not null);
        Assert.Equal((SuperAdminId, true, CompanyA), (edit.ActorUserId!.Value, edit.ViaImpersonation, edit.CompanyId!.Value));
        var start = Assert.Single(rows, a => a.Action == "impersonation-start");
        Assert.Equal((SuperAdminId, CompanyA), (start.ActorUserId!.Value, start.CompanyId!.Value));
        Assert.Equal("Support call about stock", JsonElement.Parse(start.Changes!).GetProperty("reason").GetProperty("new").GetString());

        // The company sees the entry with the Super Admin's name.
        using var admin = await AsAsync(AshaId);
        var trail = await ExpectAsync(admin.GetAsync($"/v1/audit-log?entityId={staffId}"), HttpStatusCode.OK);
        var entry = trail.GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("action").GetString() == "update" && i.GetProperty("actorRoleKind").GetString() == "super_admin");
        Assert.Equal("Sam Super", entry.GetProperty("actorName").GetString());
        Assert.True(entry.GetProperty("viaImpersonation").GetBoolean());
    }

    [Fact]
    [Trait("Scenario", "BE-T-068")]
    public async Task ChangeToTheOwnPlatformRowWhileActing_IsRefusedAndTheRefusalBelongsToTheCompanysTrail()
    {
        using var platform = await AsAsync(SuperAdminId);
        var (client, _) = await LoginAsAsync(platform, CompanyA);
        using var acting = client;
        var me = await ExpectAsync(acting.GetAsync("/v1/me"), HttpStatusCode.OK);

        await ExpectProblemAsync(
            acting.PatchAsJsonAsync("/v1/me", new { version = me.GetProperty("version").GetInt64(), fullName = "Sam Support" }), 403, "forbidden");

        var rows = await AuditRowsAsync();
        Assert.DoesNotContain(rows, a => a.EntityId == SuperAdminId && a.Action == "update");
        // The refusal names no company itself: it is filed under the one acted as.
        var row = Assert.Single(rows, a => a.Action == "permission-denied");
        Assert.Equal((SuperAdminId, true, CompanyA), (row.ActorUserId!.Value, row.ViaImpersonation, row.CompanyId!.Value));
    }

    [Fact]
    [Trait("Scenario", "BE-T-069")]
    public async Task Token_LastsThirtyMinutes_HasNoRefreshToken_AndCanBeEnded()
    {
        using var platform = await AsAsync(SuperAdminId);
        var startedAt = Factory.Clock.UtcNow;
        var (client, token) = await LoginAsAsync(platform, CompanyA);
        using var acting = client;
        Assert.False(token.TryGetProperty("refreshToken", out _));
        Assert.Equal(startedAt.AddMinutes(30), token.GetProperty("expiresAt").GetDateTimeOffset(), TimeSpan.FromSeconds(1));
        var jwt = new JsonWebToken(token.GetProperty("accessToken").GetString());
        Assert.Equal(SuperAdminId.ToString(), jwt.GetClaim("act").Value);
        Assert.Equal(CompanyA.ToString(), jwt.GetClaim("cid").Value);
        var session = await SessionRowAsync(Guid.Parse(jwt.GetClaim("sid").Value));
        Assert.Null(session.RefreshTokenHash);
        Assert.Null(session.CompanyId);
        Assert.Equal(CompanyA, session.ImpersonatedCompanyId);

        Advance(TimeSpan.FromMinutes(20));
        await ExpectAsync(acting.GetAsync("/v1/staff"), HttpStatusCode.OK);
        Advance(TimeSpan.FromMinutes(11));
        using (var expired = await acting.GetAsync("/v1/staff"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
        }

        // Ended on request: the session is revoked and the token refused from then on.
        using var fresh = await AsAsync(SuperAdminId);
        var (secondClient, second) = await LoginAsAsync(fresh, CompanyA);
        using var again = secondClient;
        await ExpectAsync(again.PostAsync("/v1/platform/impersonation/end", null), HttpStatusCode.NoContent);
        await ExpectProblemAsync(again.GetAsync("/v1/staff"), 401, "session-expired");
        await ExpectProblemAsync(again.PostAsync("/v1/platform/impersonation/end", null), 401, "session-expired");
        var ended = await SessionRowAsync(Guid.Parse(new JsonWebToken(second.GetProperty("accessToken").GetString()).GetClaim("sid").Value));
        Assert.Equal("impersonation-ended", ended.RevokeReason);
        var row = Assert.Single(await AuditRowsAsync(), a => a.Action == "impersonation-end");
        Assert.Equal((SuperAdminId, true, CompanyA), (row.ActorUserId!.Value, row.ViaImpersonation, row.CompanyId!.Value));
        // The Super Admin's own session goes on.
        await ExpectAsync(fresh.GetAsync(Platform), HttpStatusCode.OK);
    }

    /// <summary>WB-1.1.4 finding F-1: the refresh cookie of the browser belongs to the Super Admin, not to the 'login as' session.</summary>
    [Fact]
    [Trait("Scenario", "BE-020")]
    public async Task LogoutWithALoginAsToken_EndsOnlyThatSessionAndKeepsTheSuperAdminsCookie()
    {
        using var platform = await AsAsync(SuperAdminId);
        var (client, token) = await LoginAsAsync(platform, CompanyA);
        using var acting = client;

        using (var response = await acting.PostAsync("/v1/auth/logout", null))
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            Assert.False(response.Headers.Contains("Set-Cookie"));
        }

        await ExpectProblemAsync(acting.GetAsync("/v1/staff"), 401, "session-expired");
        var session = await SessionRowAsync(Guid.Parse(new JsonWebToken(token.GetProperty("accessToken").GetString()).GetClaim("sid").Value));
        Assert.Equal("impersonation-ended", session.RevokeReason);
        var rows = await AuditRowsAsync();
        var row = Assert.Single(rows, a => a.Action == "impersonation-end");
        Assert.Equal((SuperAdminId, true, CompanyA), (row.ActorUserId!.Value, row.ViaImpersonation, row.CompanyId!.Value));
        Assert.DoesNotContain(rows, a => a.Action == "logout");
        await ExpectAsync(platform.GetAsync(Platform), HttpStatusCode.OK);

        // The Super Admin's own sign-out still expires the cookie.
        using var own = await platform.PostAsync("/v1/auth/logout", null);
        Assert.Contains(own.Headers.GetValues("Set-Cookie"), c => c.StartsWith(CookieName + "=;", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Scenario", "BE-T-070")]
    public async Task PlatformEndpoints_RefuseImpersonationTokensAndCompanyUsers()
    {
        using var platform = await AsAsync(SuperAdminId);
        var (client, _) = await LoginAsAsync(platform, CompanyA);
        using var acting = client;
        using var admin = await AsAsync(AshaId);
        var roleId = await AddRoleAsync(CompanyA, "Everything", [.. ModuleCatalogue.Everything.Grants.Select(g => g.ToString())]);
        using var staff = await AsAsync(await AddStaffAsync(CompanyA, "Paul Platform", roleId));
        using var anonymous = Anonymous();

        // Every platform route there is, so a new one is covered by itself.
        var routes = Factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(e => (Path: "/" + e.RoutePattern.RawText!.TrimStart('/'), Method: e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods[0]))
            .Where(r => r.Path.StartsWith("/v1/platform/", StringComparison.Ordinal))
            .ToList();
        Assert.True(routes.Count >= 18, $"Only {routes.Count} platform routes were found.");

        foreach (var (pattern, method) in routes)
        {
            var path = System.Text.RegularExpressions.Regex.Replace(pattern, @"\{[^}]+\}", CompanyB.ToString());
            var isEnd = path == "/v1/platform/impersonation/end";
            var refused = isEnd ? new[] { admin, staff, platform } : [acting, admin, staff];
            foreach (var caller in refused)
            {
                using var request = new HttpRequestMessage(new HttpMethod(method!), path) { Content = JsonContent.Create(new { version = 1, name = "x", permissions = Array.Empty<object>(), reason = "Test", action = "suspend", fullName = "x", email = "x@example.test" }) };
                using var response = await caller.SendAsync(request);
                Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{method} {path}: {(int)response.StatusCode}");
            }

            using var unsigned = new HttpRequestMessage(new HttpMethod(method!), path) { Content = JsonContent.Create(new { }) };
            using var answer = await anonymous.SendAsync(unsigned);
            Assert.True(answer.StatusCode == HttpStatusCode.Unauthorized, $"anonymous {method} {path}: {(int)answer.StatusCode}");
        }
    }

    [Theory]
    [Trait("Scenario", "BE-T-070")]
    [InlineData("POST", "/v1/auth/change-password")]
    [InlineData("POST", "/v1/auth/logout-all")]
    [InlineData("GET", "/v1/auth/sessions")]
    [InlineData("DELETE", "/v1/auth/sessions/{own}")]
    [InlineData("PATCH", "/v1/me")]
    [InlineData("PUT", "/v1/devices/current/push-token")]
    [InlineData("DELETE", "/v1/devices/current/push-token")]
    public async Task OwnAccountRoutes_RefuseImpersonationTokens(string method, string route)
    {
        using var platform = await AsAsync(SuperAdminId);
        var sessions = await ExpectAsync(platform.GetAsync("/v1/auth/sessions"), HttpStatusCode.OK);
        var own = sessions.GetProperty("items").EnumerateArray().Single(s => s.GetProperty("current").GetBoolean()).GetProperty("id").GetString()!;
        var (client, _) = await LoginAsAsync(platform, CompanyA);
        using var acting = client;
        using var request = new HttpRequestMessage(new HttpMethod(method), route.Replace("{own}", own, StringComparison.Ordinal)) { Content = JsonContent.Create(new { }) };

        await ExpectProblemAsync(acting.SendAsync(request), 403, "forbidden");

        await ExpectAsync(acting.GetAsync("/v1/me"), HttpStatusCode.OK);
        await ExpectAsync(acting.GetAsync("/v1/me/permissions"), HttpStatusCode.OK);
        // The Super Admin's own session is untouched.
        await ExpectAsync(platform.GetAsync(Platform), HttpStatusCode.OK);
    }

    [Fact]
    [Trait("Scenario", "BE-T-070")]
    public async Task ActingAsOneCompany_ShowsNothingOfAnother()
    {
        using var platform = await AsAsync(SuperAdminId);
        using var otherAdmin = await AsAsync(ChitraId);
        var otherFile = await UploadAsync(otherAdmin);
        var otherRole = await AddRoleAsync(CompanyB, "Beta only", "staff:view");
        var (client, _) = await LoginAsAsync(platform, CompanyA);
        using var acting = client;

        await ExpectProblemAsync(acting.GetAsync($"/v1/staff/{BharatId}"), 404, "not-found");
        await ExpectProblemAsync(acting.GetAsync($"/v1/roles/{otherRole}"), 404, "not-found");
        await ExpectProblemAsync(acting.GetAsync($"/v1/files/{otherFile}"), 404, "not-found");
        var staff = await ExpectAsync(acting.GetAsync("/v1/staff"), HttpStatusCode.OK);
        Assert.Empty(staff.GetProperty("items").EnumerateArray());
        var trail = await ExpectAsync(acting.GetAsync("/v1/audit-log?pageSize=100"), HttpStatusCode.OK);
        Assert.All(trail.GetProperty("items").EnumerateArray(), i => Assert.Equal(CompanyA, i.GetProperty("companyId").GetGuid()));
    }

    [Fact]
    [Trait("Scenario", "BE-018")]
    public async Task ASuspendedCompanyCanBeEnteredForSupport_ADeletedOneCannot()
    {
        using var platform = await AsAsync(SuperAdminId);
        await ExpectAsync(StatusAsync(platform, CompanyA, "suspend"), HttpStatusCode.OK);
        var (suspendedClient, _) = await LoginAsAsync(platform, CompanyA);
        using var suspended = suspendedClient;
        var me = await ExpectAsync(suspended.GetAsync("/v1/me"), HttpStatusCode.OK);
        Assert.Equal("suspended", me.GetProperty("company").GetProperty("status").GetString());
        await ExpectAsync(suspended.GetAsync("/v1/staff"), HttpStatusCode.OK);

        await ExpectAsync(platform.DeleteAsync($"{Platform}/{CompanyB}"), HttpStatusCode.NoContent);
        await ExpectProblemAsync(platform.PostAsJsonAsync($"{Platform}/{CompanyB}/impersonation", new { reason = "Support" }), 404, "not-found");

        await ExpectProblemAsync(platform.PostAsJsonAsync($"{Platform}/{Guid.NewGuid()}/impersonation", new { reason = "Support" }), 404, "not-found");
        await ExpectProblemAsync(platform.PostAsJsonAsync($"{Platform}/{CompanyA}/impersonation", new { reason = "" }), 400, "validation-failed");
    }

    [Fact]
    [Trait("Scenario", "BE-T-071")]
    public async Task Usage_CountsUsersAndStorageOfThatCompanyOnly()
    {
        await AddStaffAsync(CompanyA, "Uma Staff");
        await AddStaffAsync(CompanyA, "Ved Staff");
        using var platform = await AsAsync(SuperAdminId);
        using var admin = await AsAsync(AshaId);
        using var otherAdmin = await AsAsync(ChitraId);
        foreach (var (client, size) in new[] { (admin, 1000), (admin, 2500), (otherAdmin, 700) })
        {
            using var form = Upload(Png(size));
            await ExpectAsync(client.PostAsync("/v1/files", form), HttpStatusCode.Created);
        }

        var usage = await ExpectAsync(platform.GetAsync($"{Platform}/{CompanyA}/usage"), HttpStatusCode.OK);

        Assert.Equal(3, usage.GetProperty("users").GetInt32());
        Assert.Equal(3500, usage.GetProperty("storageBytes").GetInt64());
        Assert.Equal(0, usage.GetProperty("products").GetInt32());
        Assert.Equal(0, usage.GetProperty("ordersThisMonth").GetInt32());
        // No subscription, so no plan maximums.
        Assert.Equal(System.Text.Json.JsonValueKind.Null, usage.GetProperty("maxStaff").ValueKind);
        var empty = (await CreateCompanyAsync(platform, "Empty Foods", "EMPTY1234E")).GetProperty("id").GetGuid();
        var none = await ExpectAsync(platform.GetAsync($"{Platform}/{empty}/usage"), HttpStatusCode.OK);
        Assert.Equal(0, none.GetProperty("storageBytes").GetInt64());
        await ExpectProblemAsync(platform.GetAsync($"{Platform}/{Guid.NewGuid()}/usage"), 404, "not-found");
    }
}
