using System.Net;
using System.Net.Http.Json;

using Kalgee.Domain.Users;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.Auth;

public sealed class SessionTests : AuthTestBase
{
    private const string SessionsPath = "/v1/auth/sessions";
    private const string PushPath = "/v1/devices/current/push-token";

    public SessionTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-031")]
    public async Task LogoutAll_WithTwoSessions_StopsBothRefreshTokens()
    {
        var web = await SignInAsync(EmailA);
        var phone = await SignInAsync(EmailA, mobile: true, deviceName: "Pixel 8", pushToken: "push-token-device-one");
        var other = await SignInAsync(EmailB);

        using var response = await SendAsAsync(web, HttpMethod.Post, "/v1/auth/logout-all");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Contains("expires=Thu, 01 Jan 1970", SetCookie(response), StringComparison.OrdinalIgnoreCase);
        using var webRefresh = await RefreshAsync(web);
        using var phoneRefresh = await RefreshAsync(phone);
        Assert.Equal(HttpStatusCode.Unauthorized, webRefresh.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, phoneRefresh.StatusCode);
        Assert.Equal(0, await ActiveSessionCountAsync(AshaId));
        Assert.Null((await SessionRowAsync(phone.SessionId)).PushToken);
        // Another user is not touched.
        Assert.Equal(1, await ActiveSessionCountAsync(BharatId));
        using var otherRefresh = await RefreshAsync(other);
        Assert.Equal(HttpStatusCode.OK, otherRefresh.StatusCode);
    }

    [Fact]
    [Trait("Scenario", "BE-T-032")]
    public async Task ApiCallAndRefresh_After31IdleMinutes_Return401SessionExpiredAndRevoke()
    {
        var session = await SignInAsync(EmailA, mobile: true);
        Advance(TimeSpan.FromMinutes(31));

        using var call = await SendAsAsync(await WithFreshAccessTokenAsync(session, AshaId), HttpMethod.Get, SessionsPath);
        using var refresh = await RefreshAsync(session);

        await AssertProblemAsync(call, 401, "session-expired");
        await AssertProblemAsync(refresh, 401, "session-expired");
        var row = await SessionRowAsync(session.SessionId);
        Assert.Equal(UserSession.ReasonIdleTimeout, row.RevokeReason);
        Assert.Equal(Factory.Clock.UtcNow, row.RevokedAt);
    }

    [Fact]
    [Trait("Scenario", "BE-T-032")]
    public async Task Refresh_After31IdleMinutesWithoutAnyOtherCall_Returns401SessionExpired()
    {
        var session = await SignInAsync(EmailA);
        Advance(TimeSpan.FromMinutes(31));

        using var refresh = await RefreshAsync(session);

        await AssertProblemAsync(refresh, 401, "session-expired");
        Assert.Equal(UserSession.ReasonIdleTimeout, (await SessionRowAsync(session.SessionId)).RevokeReason);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Scenario", "BE-T-032")]
    public async Task BUG002_LogoutAfterTheIdleTimeout_IsRefusedAndRemovesTheDeadCookie(bool accessTokenStillValid)
    {
        var session = await SignInAsync(EmailA);
        Advance(TimeSpan.FromMinutes(31));
        var bearer = accessTokenStillValid ? (await WithFreshAccessTokenAsync(session, AshaId)).AccessToken : session.AccessToken;

        using var logout = await LogoutWithCookieAsync(bearer, session.RefreshToken);

        Assert.Equal(HttpStatusCode.Unauthorized, logout.StatusCode);
        Assert.StartsWith(CookieName + "=;", SetCookie(logout), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Scenario", "BE-T-032")]
    public async Task BUG002_RefreshAfterTheIdleTimeout_RemovesTheDeadCookie()
    {
        var session = await SignInAsync(EmailA);
        Advance(TimeSpan.FromMinutes(31));

        using var refresh = await RefreshAsync(session);

        await AssertProblemAsync(refresh, 401, "session-expired");
        Assert.StartsWith(CookieName + "=;", SetCookie(refresh), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Scenario", "BE-T-032")]
    public async Task BUG002_ARefusedCall_KeepsTheCookieOfALiveSessionAndAnUnknownCookie()
    {
        var session = await SignInAsync(EmailA);

        using var badBearer = await LogoutWithCookieAsync("not-a-token", session.RefreshToken);
        using var unknown = await RefreshWithCookieAsync("not-a-current-refresh-token");

        Assert.Equal(HttpStatusCode.Unauthorized, badBearer.StatusCode);
        Assert.False(badBearer.Headers.Contains("Set-Cookie"));
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.False(unknown.Headers.Contains("Set-Cookie"));
        using var stillAlive = await RefreshAsync(session);
        Assert.Equal(HttpStatusCode.OK, stillAlive.StatusCode);
    }

    [Fact]
    [Trait("Scenario", "BE-T-032")]
    public async Task BUG002_RefreshOfASessionEndedFromAnotherDevice_RemovesTheDeadCookie()
    {
        var web = await SignInAsync(EmailA);
        var phone = await SignInAsync(EmailA, mobile: true);
        using var ended = await SendAsAsync(phone, HttpMethod.Post, "/v1/auth/logout-all");
        Assert.Equal(HttpStatusCode.NoContent, ended.StatusCode);

        using var refresh = await RefreshAsync(web);

        await AssertProblemAsync(refresh, 401, "session-expired");
        Assert.StartsWith(CookieName + "=;", SetCookie(refresh), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(60)]
    [Trait("Scenario", "BE-T-032")]
    public async Task BUG002_ARotatedToken_NeverRemovesTheNewerCookie(int secondsAfterRotation)
    {
        var session = await SignInAsync(EmailA);
        using var rotated = await RefreshAsync(session);
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        Advance(TimeSpan.FromSeconds(secondsAfterRotation));

        using var replay = await RefreshAsync(session);

        Assert.False(replay.IsSuccessStatusCode);
        Assert.False(replay.Headers.Contains("Set-Cookie"));
    }

    private async Task<HttpResponseMessage> LogoutWithCookieAsync(string accessToken, string refreshToken)
    {
        using var client = Bearer(accessToken);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/auth/logout");
        request.Headers.Add("Cookie", $"{CookieName}={Uri.EscapeDataString(refreshToken)}");
        return await client.SendAsync(request);
    }

    [Fact]
    [Trait("Scenario", "BE-T-032")]
    public async Task Activity_WithinTheTimeout_KeepsTheSessionAliveAndIsWrittenAtMostOncePerMinute()
    {
        var session = await SignInAsync(EmailA);
        var signedInAt = Factory.Clock.UtcNow;
        Advance(TimeSpan.FromSeconds(59));
        (await SendAsAsync(session, HttpMethod.Get, SessionsPath)).Dispose();
        Assert.Equal(signedInAt, (await SessionRowAsync(session.SessionId)).LastActivityAt);

        for (var i = 0; i < 3; i++)
        {
            Advance(TimeSpan.FromMinutes(29));
            session = await WithFreshAccessTokenAsync(session, AshaId);
            using var call = await SendAsAsync(session, HttpMethod.Get, SessionsPath);
            Assert.Equal(HttpStatusCode.OK, call.StatusCode);
        }

        Assert.Equal(Factory.Clock.UtcNow, (await SessionRowAsync(session.SessionId)).LastActivityAt);
    }

    [Fact]
    [Trait("Scenario", "BE-T-033")]
    public async Task MobileSession_IsListedByDeviceName_AndLogoutRemovesItsPushToken()
    {
        var phone = await SignInAsync(MobileA, mobile: true, deviceName: "Pixel 8", pushToken: "push-token-device-one");

        var listed = Assert.Single(await SessionsOfAsync(phone));
        Assert.Equal("Pixel 8", listed.GetProperty("deviceName").GetString());
        Assert.Equal("android", listed.GetProperty("platform").GetString());
        Assert.True(listed.GetProperty("hasPushToken").GetBoolean());
        Assert.True(listed.GetProperty("current").GetBoolean());
        Assert.False(listed.TryGetProperty("pushToken", out _));
        Assert.Equal("push-token-device-one", (await SessionRowAsync(phone.SessionId)).PushToken);

        using var logout = await SendAsAsync(phone, HttpMethod.Post, "/v1/auth/logout");

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        var row = await SessionRowAsync(phone.SessionId);
        Assert.Null(row.PushToken);
        Assert.Null(row.PushProvider);
        Assert.Equal(UserSession.ReasonLogout, row.RevokeReason);
    }

    [Fact]
    [Trait("Scenario", "BE-T-033")]
    public async Task List_IsPaged_NewestActivityFirst_AndFlagsTheCurrentSession()
    {
        var old = await SignInAsync(EmailA, deviceName: "Old laptop");
        Advance(TimeSpan.FromMinutes(2));
        var current = await SignInAsync(EmailA, deviceName: "New laptop");

        using var response = await SendAsAsync(current, HttpMethod.Get, SessionsPath + "?page=1&pageSize=1");
        var page = await ReadJsonAsync(response);

        Assert.Equal(2, page.GetProperty("totalCount").GetInt64());
        Assert.True(page.GetProperty("hasNextPage").GetBoolean());
        Assert.Equal("New laptop", page.GetProperty("items")[0].GetProperty("deviceName").GetString());
        var all = await SessionsOfAsync(current);
        Assert.Equal([current.SessionId, old.SessionId], all.Select(s => s.GetProperty("id").GetGuid()));
        Assert.Equal([true, false], all.Select(s => s.GetProperty("current").GetBoolean()));
        using var tooBig = await SendAsAsync(current, HttpMethod.Get, SessionsPath + "?pageSize=101");
        await AssertProblemAsync(tooBig, 400, "validation-failed");
    }

    [Theory]
    [Trait("Scenario", "BE-T-034")]
    [InlineData(CompanyKind.SameCompany)]
    [InlineData(CompanyKind.OtherCompany)]
    public async Task Revoke_AnotherUsersSession_Returns404AndLeavesItActive(CompanyKind kind)
    {
        var mine = await SignInAsync(EmailA);
        var email = EmailB;
        if (kind == CompanyKind.SameCompany)
        {
            email = "colleague@example.test";
            await AddUserAsync(CompanyA, RoleKind.Staff, "Col League", email, null);
        }

        var theirs = await SignInAsync(email);

        using var response = await SendAsAsync(mine, HttpMethod.Delete, $"{SessionsPath}/{theirs.SessionId}");

        await AssertProblemAsync(response, 404, "not-found");
        Assert.Null((await SessionRowAsync(theirs.SessionId)).RevokedAt);
        Assert.DoesNotContain(await SessionsOfAsync(mine), s => s.GetProperty("id").GetGuid() == theirs.SessionId);
    }

    [Fact]
    [Trait("Scenario", "BE-T-034")]
    public async Task Revoke_OwnOtherSession_LogsOutThatDeviceOnly()
    {
        var current = await SignInAsync(EmailA);
        var phone = await SignInAsync(EmailA, mobile: true);

        using var response = await SendAsAsync(current, HttpMethod.Delete, $"{SessionsPath}/{phone.SessionId}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.Single(await SessionsOfAsync(current));
        using var refresh = await RefreshAsync(phone);
        await AssertProblemAsync(refresh, 401, "session-expired");
        using var again = await SendAsAsync(current, HttpMethod.Delete, $"{SessionsPath}/{phone.SessionId}");
        await AssertProblemAsync(again, 404, "not-found");
    }

    [Fact]
    [Trait("Scenario", "BE-T-035")]
    public async Task PushToken_RegisteredBySecondSession_IsOnlyOnTheSecond()
    {
        var first = await SignInAsync(EmailA, mobile: true);
        var second = await SignInAsync(EmailB, mobile: true);
        const string shared = "shared-device-push-value";
        var body = new { token = shared, provider = "apns" };
        (await SendAsAsync(first, HttpMethod.Put, PushPath, body)).Dispose();

        using var response = await SendAsAsync(second, HttpMethod.Put, PushPath, body);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null((await SessionRowAsync(first.SessionId)).PushToken);
        var row = await SessionRowAsync(second.SessionId);
        Assert.Equal(shared, row.PushToken);
        Assert.Equal(PushProvider.Apns, row.PushProvider);
    }

    [Fact]
    [Trait("Scenario", "BE-T-035")]
    public async Task PushToken_SentWithALaterSignIn_MovesToTheNewSession()
    {
        var first = await SignInAsync(EmailA, mobile: true, pushToken: "push-token-device-one");

        var second = await SignInAsync(EmailA, mobile: true, pushToken: "push-token-device-one");

        Assert.Null((await SessionRowAsync(first.SessionId)).PushToken);
        Assert.Equal("push-token-device-one", (await SessionRowAsync(second.SessionId)).PushToken);
    }

    [Fact]
    [Trait("Scenario", "BE-T-035")]
    public async Task PushToken_TakenByAParallelRequest_IsRetriedInsteadOfFailing()
    {
        const string shared = "push-token-device-race";
        var first = await SignInAsync(EmailA, mobile: true);
        var second = await SignInAsync(EmailB, mobile: true);

        using var response = await WhileAnotherWriteTakesThePushTokenAsync(
            first.SessionId, shared, () => SendAsAsync(second, HttpMethod.Put, PushPath, new { token = shared, provider = "fcm" }));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null((await SessionRowAsync(first.SessionId)).PushToken);
        Assert.Equal(shared, (await SessionRowAsync(second.SessionId)).PushToken);
    }

    [Fact]
    [Trait("Scenario", "BE-009")]
    public async Task PushToken_CanBeRemoved_AlsoWhenNoneIsSet_AndIsValidated()
    {
        var phone = await SignInAsync(EmailA, mobile: true, pushToken: "push-token-device-one");

        using var removed = await SendAsAsync(phone, HttpMethod.Delete, PushPath);
        using var removedAgain = await SendAsAsync(phone, HttpMethod.Delete, PushPath);
        using var invalid = await SendAsAsync(phone, HttpMethod.Put, PushPath, new { token = "short", provider = "fcm" });

        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, removedAgain.StatusCode);
        await AssertProblemAsync(invalid, 400, "validation-failed");
        Assert.Null((await SessionRowAsync(phone.SessionId)).PushToken);
    }

    [Fact]
    [Trait("Scenario", "BE-T-036")]
    public async Task RevokedSession_UnexpiredAccessToken_Returns401OnTheNextRequest()
    {
        var current = await SignInAsync(EmailA);
        var phone = await SignInAsync(EmailA, mobile: true);
        using (var before = await SendAsAsync(phone, HttpMethod.Get, SessionsPath))
        {
            // The session state is cached now; revocation must evict it.
            Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        }

        (await SendAsAsync(current, HttpMethod.Delete, $"{SessionsPath}/{phone.SessionId}")).Dispose();
        using var after = await SendAsAsync(phone, HttpMethod.Get, SessionsPath);

        await AssertProblemAsync(after, 401, "session-expired");
        Assert.True(after.Headers.CacheControl!.NoStore);
    }

    [Theory]
    [Trait("Scenario", "BE-009")]
    [InlineData("POST", "/v1/auth/logout")]
    [InlineData("POST", "/v1/auth/logout-all")]
    [InlineData("POST", "/v1/auth/change-password")]
    [InlineData("GET", SessionsPath)]
    [InlineData("DELETE", SessionsPath + "/01900000-0000-7000-8000-000000000000")]
    [InlineData("PUT", PushPath)]
    [InlineData("DELETE", PushPath)]
    public async Task ProtectedOperation_WithoutAValidToken_Returns401(string method, string path)
    {
        var session = await SignInAsync(EmailA);
        var parts = session.AccessToken.Split('.');
        var tampered = $"{parts[0]}.{parts[1]}.{new string('A', parts[2].Length)}";
        foreach (var token in new[] { null, tampered })
        {
            using var client = token is null ? Anonymous() : Bearer(token);
            using var request = new HttpRequestMessage(new HttpMethod(method), path) { Content = JsonContent.Create(new { }) };

            using var response = await client.SendAsync(request);

            await AssertProblemAsync(response, 401, "unauthenticated");
        }
    }

    [Fact]
    [Trait("Scenario", "BE-009")]
    public async Task AccessToken_After10MinutesAnd30SecondsSkew_IsRefused()
    {
        var session = await SignInAsync(EmailA);
        Advance(TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(29));
        using var withinSkew = await SendAsAsync(session, HttpMethod.Get, SessionsPath);
        Advance(TimeSpan.FromSeconds(1));
        using var expired = await SendAsAsync(session, HttpMethod.Get, SessionsPath);

        Assert.Equal(HttpStatusCode.OK, withinSkew.StatusCode);
        await AssertProblemAsync(expired, 401, "unauthenticated");
    }

    /// <summary>Cross-tenant checks of the tables added by this batch (SEC-003).</summary>
    [Fact]
    [Trait("Scenario", "BE-009")]
    public async Task UsersAndSessions_OfAnotherCompany_AreNotVisible()
    {
        await SignInAsync(EmailA);
        var other = await SignInAsync(EmailB);

        await using var asA = Factory.CreateDbContext(CompanyA);
        Assert.Equal([EmailA], await asA.Users.AsNoTracking().Select(u => u.Email).ToListAsync());
        await using var noTenant = Factory.CreateDbContext(null);
        await Assert.ThrowsAsync<Kalgee.Application.Common.Errors.TenantContextMissingException>(() => noTenant.Users.ToListAsync());
        var visible = Assert.Single(await SessionsOfAsync(other));
        Assert.Equal(other.SessionId, visible.GetProperty("id").GetGuid());
        Assert.Equal(CompanyB, (await SessionRowAsync(other.SessionId)).CompanyId);
        Assert.Equal(1, await InScopeAsync(s => s.GetRequiredService<TestDbContext>().UserSessions.CountAsync(x => x.CompanyId == CompanyB)));
    }

    public enum CompanyKind
    {
        SameCompany,
        OtherCompany,
    }
}
