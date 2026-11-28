using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

using Kalgee.IntegrationTests.TestSupport;

using Konscious.Security.Cryptography;

using Microsoft.IdentityModel.JsonWebTokens;

namespace Kalgee.IntegrationTests.Auth;

public sealed class LoginTests : AuthTestBase
{
    public LoginTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Theory]
    [Trait("Scenario", "BE-T-024")]
    [InlineData("9800000001")]
    [InlineData("+91 98000 00001")]
    [InlineData(" Asha.Admin@EXAMPLE.test ")]
    public async Task Login_WithMobileOrEmail_IssuesTokensAndASessionRow(string identifier)
    {
        using var response = await LoginResponseAsync(identifier);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ReadJsonAsync(response);
        var token = new JsonWebToken(body.GetProperty("accessToken").GetString());
        var sessionId = body.GetProperty("sessionId").GetGuid();
        Assert.Equal("HS256", token.Alg);
        Assert.Equal(AshaId.ToString(), token.Subject);
        Assert.Equal(sessionId.ToString(), token.GetClaim("sid").Value);
        Assert.Equal(CompanyA.ToString(), token.GetClaim("cid").Value);
        Assert.Equal("company_admin", token.GetClaim("rk").Value);
        // No permissions and no personal data in the token (SEC-BE-003).
        Assert.Equal(["aud", "cid", "exp", "iat", "iss", "nbf", "rk", "sid", "sub"], token.Claims.Select(c => c.Type).Order());
        Assert.Equal(TimeSpan.FromMinutes(10), token.ValidTo - token.ValidFrom);
        Assert.Equal(30, body.GetProperty("idleTimeoutMinutes").GetInt32());
        var user = body.GetProperty("user");
        Assert.Equal("Alpha Foods", user.GetProperty("company").GetProperty("name").GetString());
        Assert.Equal("active", user.GetProperty("company").GetProperty("status").GetString());
        Assert.False(user.TryGetProperty("passwordHash", out _));

        var session = await SessionRowAsync(sessionId);
        Assert.Equal(AshaId, session.UserId);
        Assert.Equal(CompanyA, session.CompanyId);
        Assert.Equal("Chrome on Windows", session.DeviceName);
        Assert.Equal(Factory.Clock.UtcNow, session.LastActivityAt);
        Assert.Equal(Factory.Clock.UtcNow, (await UserRowAsync(AshaId)).LastLoginAt);
    }

    [Fact]
    [Trait("Scenario", "BE-T-025")]
    public async Task Login_WrongPasswordAndUnknownIdentifier_GiveTheSameAnswer()
    {
        var answers = new List<string>();
        foreach (var identifier in new[] { EmailA, "nobody@example.test", "9811111111", "not an identifier" })
        {
            using var response = await LoginResponseAsync(identifier, "wrong-phrase-123");
            await AssertProblemAsync(response, 401, "invalid-credentials");
            var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
            body.Remove("traceId");
            answers.Add(body.ToJsonString());
        }

        Assert.Single(answers.Distinct());
    }

    [Theory]
    [Trait("Scenario", "BE-T-026")]
    [InlineData(EmailA)]
    [InlineData("nobody@example.test")]
    public async Task Login_SixthAttemptAfterFiveFailures_IsLockedWithRetryAfterForKnownAndUnknown(string identifier)
    {
        for (var i = 0; i < 5; i++)
        {
            using var failure = await LoginResponseAsync(identifier, "wrong-phrase-123");
            await AssertProblemAsync(failure, 401, "invalid-credentials");
        }

        using var locked = await LoginResponseAsync(identifier);

        await AssertProblemAsync(locked, 429, "login-locked");
        Assert.Equal(TimeSpan.FromMinutes(15), locked.Headers.RetryAfter!.Delta);
        Assert.Contains("Try again later", (await ReadJsonAsync(locked)).GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Scenario", "BE-T-026")]
    public async Task Login_AfterTheLockWindow_SucceedsAndResetsTheCounter()
    {
        for (var i = 0; i < 5; i++)
        {
            (await LoginResponseAsync(EmailA, "wrong-phrase-123")).Dispose();
        }

        Advance(TimeSpan.FromMinutes(14));
        using (var stillLocked = await LoginResponseAsync(MobileA))
        {
            await AssertProblemAsync(stillLocked, 429, "login-locked");
        }

        Advance(TimeSpan.FromMinutes(1) + TimeSpan.FromSeconds(1));
        using var open = await LoginResponseAsync(EmailA);

        Assert.Equal(HttpStatusCode.OK, open.StatusCode);
        var user = await UserRowAsync(AshaId);
        Assert.Equal(0, user.FailedLoginCount);
        Assert.Null(user.LockoutUntil);
    }

    [Theory]
    [Trait("Scenario", "BE-T-026")]
    [InlineData(EmailA)]
    [InlineData("nobody@example.test")]
    public async Task Login_ParallelWrongPasswords_CheckAtMostFivePasswords(string identifier)
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => LoginResponseAsync(identifier, "wrong-phrase-123")));

        Assert.Equal([401, 401, 401, 401, 401, 429, 429, 429, 429, 429], responses.Select(r => (int)r.StatusCode).Order());
        Assert.Equal(5, Factory.Hasher.Verifications);
        Array.ForEach(responses, r => r.Dispose());
    }

    [Fact]
    [Trait("Scenario", "BE-T-026")]
    public async Task Login_CorrectPasswordStillBeingCheckedWhenOthersLockTheAccount_DoesNotSignInOrClearTheLock()
    {
        using var gate = new Gate();
        Factory.Hasher.BeforeVerify = password =>
        {
            if (password == Phrase)
            {
                gate.Wait();
            }
        };
        var correct = LoginResponseAsync(EmailA);
        await gate.Entered;
        var wrong = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => LoginResponseAsync(EmailA, "wrong-phrase-123")));
        gate.Release();

        using var response = await correct;

        await AssertProblemAsync(response, 429, "login-locked");
        Assert.Equal([401, 401, 401, 401, 429, 429, 429, 429], wrong.Select(r => (int)r.StatusCode).Order());
        Assert.Equal(5, Factory.Hasher.Verifications);
        Assert.Equal(0, await ActiveSessionCountAsync(AshaId));
        Assert.True((await UserRowAsync(AshaId)).IsLockedOut(Factory.Clock.UtcNow));
        Array.ForEach(wrong, r => r.Dispose());
    }

    [Fact]
    [Trait("Scenario", "BE-T-026")]
    public async Task Login_CorrectPasswordOnTheFifthAttempt_SignsInAndClearsItsOwnLock()
    {
        // A time finer than the database keeps, so the own lock must be recognised after rounding.
        Advance(TimeSpan.FromTicks(7));
        for (var i = 0; i < 4; i++)
        {
            (await LoginResponseAsync(EmailA, "wrong-phrase-123")).Dispose();
        }

        using var response = await LoginResponseAsync(EmailA);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var user = await UserRowAsync(AshaId);
        Assert.Equal(0, user.FailedLoginCount);
        Assert.Null(user.LockoutUntil);
        Assert.Equal(user.Version, (await ReadJsonAsync(response)).GetProperty("user").GetProperty("version").GetUInt32());
    }

    [Theory]
    [Trait("Scenario", "BE-T-026")]
    [InlineData(EmailA)]
    [InlineData("nobody@example.test")]
    public async Task Login_FailuresOlderThanTheLockWindow_AreForgottenForKnownAndUnknown(string identifier)
    {
        for (var i = 0; i < 4; i++)
        {
            (await LoginResponseAsync(identifier, "wrong-phrase-123")).Dispose();
        }

        Advance(TimeSpan.FromMinutes(15));
        for (var i = 0; i < 5; i++)
        {
            using var failure = await LoginResponseAsync(identifier, "wrong-phrase-123");
            await AssertProblemAsync(failure, 401, "invalid-credentials");
        }

        using var locked = await LoginResponseAsync(identifier, "wrong-phrase-123");
        await AssertProblemAsync(locked, 429, "login-locked");
        Assert.Equal(TimeSpan.FromMinutes(15), locked.Headers.RetryAfter!.Delta);
    }

    [Fact]
    [Trait("Scenario", "BE-008")]
    public async Task Login_PushTokenTakenByAParallelRequest_IsRetriedAndMovesToTheNewSession()
    {
        const string shared = "push-token-device-race";
        var other = await SignInAsync(EmailB, mobile: true);

        using var response = await WhileAnotherWriteTakesThePushTokenAsync(
            other.SessionId, shared, () => LoginResponseAsync(EmailA, mobile: true, pushToken: shared));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var session = await ReadSignedInAsync(response);
        Assert.Equal(shared, (await SessionRowAsync(session.SessionId)).PushToken);
        Assert.Null((await SessionRowAsync(other.SessionId)).PushToken);
        Assert.Equal(1, await ActiveSessionCountAsync(AshaId));
    }

    [Theory]
    [Trait("Scenario", "BE-008")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Login_WithAnOldHash_SignsInAndUpgradesIt_AlsoWhenThePushTokenWriteIsRetried(bool pushTokenRace)
    {
        const string shared = "push-token-rehash-race";
        var other = await SignInAsync(EmailB, mobile: true);
        var oldHash = HashWithOldParameters(Phrase);
        await ChangeUserAsync(AshaId, u => u.UpgradePasswordHash(oldHash));
        Task<HttpResponseMessage> Send() => LoginResponseAsync(EmailA, mobile: true, pushToken: shared);

        using var response = pushTokenRace
            ? await WhileAnotherWriteTakesThePushTokenAsync(other.SessionId, shared, Send)
            : await Send();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("$m=19456,t=2,p=1$", (await UserRowAsync(AshaId)).PasswordHash, StringComparison.Ordinal);
        Assert.Equal(1, await ActiveSessionCountAsync(AshaId));
    }

    /// <summary>A valid Argon2id hash with weaker costs than the current ones, so sign-in re-hashes it.</summary>
    private static string HashWithOldParameters(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        using var argon = new Argon2id(Encoding.UTF8.GetBytes(password)) { Salt = salt, MemorySize = 8192, Iterations = 1, DegreeOfParallelism = 1 };
        return $"$argon2id$v=19$m=8192,t=1,p=1${Convert.ToBase64String(salt).TrimEnd('=')}${Convert.ToBase64String(argon.GetBytes(32)).TrimEnd('=')}";
    }

    [Fact]
    [Trait("Scenario", "BE-T-027")]
    public async Task Login_DeactivatedUser_Returns403AccountInactive()
    {
        await ChangeUserAsync(AshaId, u => u.Deactivate());

        using var response = await LoginResponseAsync(EmailA);

        await AssertProblemAsync(response, 403, "account-inactive");
        Assert.Equal(0, await ActiveSessionCountAsync(AshaId));
    }

    [Fact]
    [Trait("Scenario", "BE-T-027")]
    public async Task Login_InvitedUser_IsRefused_WithoutRevealingTheAccountUnlessThePasswordIsProven()
    {
        var invited = await AddUserAsync(CompanyA, Kalgee.Domain.Users.RoleKind.Staff, "Ivy Invited", "ivy@example.test", null, activate: false);
        using (var unproven = await LoginResponseAsync("ivy@example.test"))
        {
            // No password exists yet, so the answer is the one for a wrong password (SEC-BE-002).
            await AssertProblemAsync(unproven, 401, "invalid-credentials");
        }

        var hash = Factory.Services.GetService(typeof(Kalgee.Application.Auth.IPasswordHasher)) as Kalgee.Application.Auth.IPasswordHasher;
        await ChangeUserAsync(invited, u => u.SetPassword(hash!.Hash(Phrase), Factory.Clock.UtcNow));
        using var proven = await LoginResponseAsync("ivy@example.test");

        await AssertProblemAsync(proven, 403, "account-inactive");
    }

    [Theory]
    [Trait("Scenario", "BE-008")]
    [InlineData("web", "android")]
    [InlineData("mobile", "web")]
    public async Task Login_ClientTypeAndPlatformDisagree_IsAValidationError(string clientType, string platform)
    {
        using var client = Anonymous();

        using var response = await client.PostAsJsonAsync("/v1/auth/login", LoginBody(EmailA, Phrase, clientType, new { name = "x", platform }));

        await AssertProblemAsync(response, 400, "validation-failed");
        Assert.True((await ReadJsonAsync(response)).GetProperty("errors").TryGetProperty("device.platform", out _));
    }

    [Theory]
    [Trait("Scenario", "BE-008")]
    [InlineData("""{"identifier":"asha.admin@example.test","password":"x","device":{"name":"x","platform":"web"}}""")]
    [InlineData("""{"identifier":"asha.admin@example.test","password":"x","clientType":"web","device":{"name":"x"}}""")]
    [InlineData("""{"identifier":"asha.admin@example.test","password":"x","clientType":0,"device":{"name":"x","platform":"web"}}""")]
    [InlineData("""{}""")]
    public async Task Login_MissingOrNumericFields_Returns400(string json)
    {
        using var client = Anonymous();

        using var response = await client.PostAsync("/v1/auth/login", new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    [Trait("Scenario", "BE-008")]
    public async Task Login_EleventhRequestInAMinuteFromOneAddress_IsRateLimited()
    {
        for (var i = 0; i < 10; i++)
        {
            using var allowed = await LoginResponseAsync($"nobody{i}@example.test");
            Assert.Equal(HttpStatusCode.Unauthorized, allowed.StatusCode);
        }

        using var limited = await LoginResponseAsync(EmailA);

        await AssertProblemAsync(limited, 429, "rate-limited");
        Assert.True(limited.Headers.RetryAfter!.Delta > TimeSpan.Zero);
    }

    [Fact]
    [Trait("Scenario", "BE-T-030")]
    public async Task SecurityEvents_LoginFailureLockoutAndLogout_AreLoggedMaskedWithoutSecrets()
    {
        var session = await SignInAsync(EmailA);
        for (var i = 0; i < 5; i++)
        {
            (await LoginResponseAsync(MobileA, "wrong-phrase-123")).Dispose();
        }

        using (var logout = await SendAsAsync(session, HttpMethod.Post, "/v1/auth/logout"))
        {
            Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        }

        var log = string.Join('\n', Factory.Logs.Entries);
        foreach (var securityEvent in new[] { "login", "login-failed", "lockout", "logout" })
        {
            Assert.Contains(Factory.Logs.Entries, e => e.Contains($"Security event \"{securityEvent}\"", StringComparison.Ordinal));
        }

        Assert.Contains("a***@e***.test", log, StringComparison.Ordinal);
        Assert.Contains("+91******0001", log, StringComparison.Ordinal);
        Assert.DoesNotContain(EmailA, log, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(MobileA, log, StringComparison.Ordinal);
        Assert.DoesNotContain(Phrase, log, StringComparison.Ordinal);
        Assert.DoesNotContain("wrong-phrase-123", log, StringComparison.Ordinal);
        Assert.DoesNotContain(session.AccessToken, log, StringComparison.Ordinal);
        Assert.DoesNotContain(session.RefreshToken, log, StringComparison.Ordinal);
    }
}
