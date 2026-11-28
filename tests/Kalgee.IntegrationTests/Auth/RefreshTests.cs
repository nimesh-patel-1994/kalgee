using System.Net;
using System.Net.Http.Json;

using Kalgee.Domain.Users;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Auth;

public sealed class RefreshTests : AuthTestBase
{
    public RefreshTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Theory]
    [Trait("Scenario", "BE-T-028")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Refresh_RotatesTheToken_AndStoresOnlyHashes(bool mobile)
    {
        var first = await SignInAsync(EmailA, mobile: mobile);
        var before = await SessionRowAsync(first.SessionId);
        Advance(TimeSpan.FromMinutes(5));

        using var response = await RefreshAsync(first);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var second = await ReadSignedInAsync(response);
        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
        Assert.NotEqual(first.AccessToken, second.AccessToken);
        Assert.Equal(first.SessionId, second.SessionId);
        var after = await SessionRowAsync(first.SessionId);
        Assert.Equal(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(second.RefreshToken)), after.RefreshTokenHash);
        Assert.Equal(before.RefreshTokenHash, after.PreviousRefreshTokenHash);
        Assert.Equal(before.RefreshExpiresAt, after.RefreshExpiresAt);
        Assert.Equal(Factory.Clock.UtcNow, after.LastActivityAt);
        using var third = await RefreshAsync(second);
        Assert.Equal(HttpStatusCode.OK, third.StatusCode);
    }

    [Fact]
    [Trait("Scenario", "BE-T-028")]
    public async Task Refresh_OldTokenWithinTenSeconds_IsARaceAndKeepsTheSession()
    {
        var first = await SignInAsync(EmailA, mobile: true);
        using var rotated = await RefreshAsync(first);
        var second = await ReadSignedInAsync(rotated);
        Advance(TimeSpan.FromSeconds(10));

        using var race = await RefreshAsync(first);

        await AssertProblemAsync(race, 409, "refresh-race");
        using var stillWorks = await RefreshAsync(second);
        Assert.Equal(HttpStatusCode.OK, stillWorks.StatusCode);
    }

    [Fact]
    [Trait("Scenario", "BE-T-028")]
    public async Task Refresh_ReuseOfARotatedTokenAfterTenSeconds_RevokesTheSession()
    {
        var first = await SignInAsync(EmailA, mobile: true, pushToken: "push-token-device-one");
        using var rotated = await RefreshAsync(first);
        var second = await ReadSignedInAsync(rotated);
        Advance(TimeSpan.FromSeconds(11));

        using var reuse = await RefreshAsync(first);

        await AssertProblemAsync(reuse, 401, "refresh-token-invalid");
        var session = await SessionRowAsync(first.SessionId);
        Assert.Equal(UserSession.ReasonRefreshReuse, session.RevokeReason);
        Assert.Null(session.PushToken);
        using var thief = await RefreshAsync(second);
        await AssertProblemAsync(thief, 401, "session-expired");
        using var access = await SendAsAsync(second, HttpMethod.Get, "/v1/auth/sessions");
        await AssertProblemAsync(access, 401, "session-expired");
        Assert.Contains(Factory.Logs.Entries, e => e.Contains("refresh-reuse", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Scenario", "BE-T-028")]
    public async Task Refresh_SameTokenTwiceAtOnce_OnlyOneRotates()
    {
        var first = await SignInAsync(EmailA, mobile: true);

        var responses = await Task.WhenAll(RefreshAsync(first), RefreshAsync(first));

        Assert.Equal([200, 409], responses.Select(r => (int)r.StatusCode).Order());
        Assert.Equal(1, await ActiveSessionCountAsync(AshaId));
        Array.ForEach(responses, r => r.Dispose());
    }

    [Fact]
    [Trait("Scenario", "BE-T-028")]
    public async Task Refresh_UnknownOrMissingToken_Returns401()
    {
        using var unknown = await RefreshWithBodyAsync("unknown-refresh-value-000000000000");
        await AssertProblemAsync(unknown, 401, "refresh-token-invalid");
        using var client = Anonymous();
        using var nothing = await client.PostAsync("/v1/auth/refresh", null);
        await AssertProblemAsync(nothing, 401, "refresh-token-invalid");
        using var tooLong = await RefreshWithBodyAsync(new string('a', 129));
        await AssertProblemAsync(tooLong, 400, "validation-failed");
    }

    [Fact]
    [Trait("Scenario", "BE-T-028")]
    public async Task Refresh_AfterThirtyDays_IsRefusedEvenForAnActiveSession()
    {
        var first = await SignInAsync(EmailA, mobile: true);
        Advance(TimeSpan.FromDays(30));

        using var response = await RefreshAsync(first);

        await AssertProblemAsync(response, 401, "refresh-token-invalid");
        Assert.Equal(UserSession.ReasonExpired, (await SessionRowAsync(first.SessionId)).RevokeReason);
    }

    [Theory]
    [Trait("Scenario", "BE-T-028")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Refresh_UserNoLongerActive_Returns401SessionExpiredAndRevokes(bool mobile)
    {
        var session = await SignInAsync(EmailA, mobile: mobile);
        await ChangeUserAsync(AshaId, u => u.Deactivate());

        using var response = await RefreshAsync(session);

        await AssertProblemAsync(response, 401, "session-expired");
        Assert.Equal(UserSession.ReasonUserInactive, (await SessionRowAsync(session.SessionId)).RevokeReason);
    }

    [Fact]
    [Trait("Scenario", "BE-008")]
    public async Task Refresh_ThirtyFirstRequestInAMinuteFromOneAddress_IsRateLimited()
    {
        for (var i = 0; i < 30; i++)
        {
            using var allowed = await RefreshWithBodyAsync("unknown-refresh-value-000000000000");
            Assert.Equal(HttpStatusCode.Unauthorized, allowed.StatusCode);
        }

        using var limited = await RefreshWithBodyAsync("unknown-refresh-value-000000000000");

        await AssertProblemAsync(limited, 429, "rate-limited");
        Assert.True(limited.Headers.RetryAfter!.Delta > TimeSpan.Zero);
    }

    [Fact]
    [Trait("Scenario", "BE-T-029")]
    public async Task WebLogin_PutsTheRefreshTokenOnlyInAHardenedCookie()
    {
        using var response = await LoginResponseAsync(EmailA);

        var cookie = SetCookie(response);
        Assert.Contains("; httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; path=/v1/auth", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; expires=", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("no-store", response.Headers.CacheControl!.ToString());
        var body = await ReadJsonAsync(response);
        Assert.False(body.TryGetProperty("refreshToken", out _));
        Assert.DoesNotContain(CookieValue(response), await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Scenario", "BE-T-029")]
    public async Task MobileLogin_PutsTheRefreshTokenInTheBodyAndSetsNoCookie()
    {
        using var response = await LoginResponseAsync(EmailA, mobile: true);

        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.False(string.IsNullOrEmpty((await ReadJsonAsync(response)).GetProperty("refreshToken").GetString()));
    }

    [Theory]
    [Trait("Scenario", "BE-T-029")]
    [InlineData(null)]
    [InlineData("XMLHttpRequest")]
    public async Task Refresh_CookieWithoutTheHeader_Returns403AndDoesNotRotate(string? header)
    {
        var session = await SignInAsync(EmailA);

        using var refused = await RefreshWithCookieAsync(session.RefreshToken, header);

        await AssertProblemAsync(refused, 403, "csrf-header-missing");
        using var accepted = await RefreshWithCookieAsync(session.RefreshToken);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.NotEqual(session.RefreshToken, CookieValue(accepted));
    }

    [Fact]
    [Trait("Scenario", "BE-T-029")]
    public async Task Refresh_TokenSentThroughTheWrongChannel_IsRefused()
    {
        var web = await SignInAsync(EmailA);
        var phone = await SignInAsync(EmailA, mobile: true);

        using var webInBody = await RefreshWithBodyAsync(web.RefreshToken);
        using var phoneInCookie = await RefreshWithCookieAsync(phone.RefreshToken);

        await AssertProblemAsync(webInBody, 401, "refresh-token-invalid");
        await AssertProblemAsync(phoneInCookie, 401, "refresh-token-invalid");
    }

    [Fact]
    [Trait("Scenario", "BE-008")]
    public async Task AnonymousEndpoints_StillWorkWhenTheCallerSendsARevokedAccessToken()
    {
        var old = await SignInAsync(EmailA);
        (await SendAsAsync(old, HttpMethod.Post, "/v1/auth/logout")).Dispose();

        using var login = await SendAsAsync(old, HttpMethod.Post, "/v1/auth/login", LoginBody(EmailA, Phrase, "web", new { name = "x", platform = "web" }));

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var client = Anonymous();
        using var preflight = new HttpRequestMessage(HttpMethod.Options, "/v1/auth/refresh");
        preflight.Headers.Add("Origin", "http://localhost:5173");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        preflight.Headers.Add("Access-Control-Request-Headers", "x-requested-with");
        using var allowed = await client.SendAsync(preflight);
        Assert.Equal("http://localhost:5173", allowed.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Equal("true", allowed.Headers.GetValues("Access-Control-Allow-Credentials").Single());
    }
}
