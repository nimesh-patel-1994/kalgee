using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;

using Kalgee.Application.Auth;
using Kalgee.Application.Common;
using Kalgee.Domain.Users;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.Auth;

public sealed class PasswordTests : AuthTestBase
{
    private const string ChangePath = "/v1/auth/change-password";
    private const string LinkPrefix = "http://admin.test/reset-password?token=";

    public PasswordTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-037")]
    public async Task Forgot_UnknownAndKnownIdentifiers_AllGet202_EmailOnlyToTheActiveUser()
    {
        await ChangeUserAsync(BharatId, u => u.Deactivate());

        foreach (var identifier in new[] { "nobody@example.test", EmailB, "9811111111", "9800000001" })
        {
            using var response = await ForgotAsync(identifier);
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
            Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        }

        var email = Assert.Single(Factory.Emails.Sent);
        Assert.Equal(EmailA, email.To);
        Assert.Equal(EmailTemplate.PasswordReset, email.Template);
    }

    [Fact]
    [Trait("Scenario", "BE-T-037")]
    public async Task Forgot_Link_UsesTheConfiguredBaseUrl_AndOnlyItsHashIsStored()
    {
        using var client = Anonymous();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/auth/forgot") { Content = JsonContent.Create(new { identifier = EmailA }) };
        request.Headers.Host = "attacker.example";

        (await client.SendAsync(request)).Dispose();

        var link = Assert.Single(Factory.Emails.Sent).Link.AbsoluteUri;
        Assert.StartsWith(LinkPrefix, link, StringComparison.Ordinal);
        var token = link[LinkPrefix.Length..];
        var row = Assert.Single(await TokensAsync());
        Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes(token)), row.TokenHash);
        Assert.Equal(Factory.Clock.UtcNow.AddMinutes(30), row.ExpiresAt);
        Assert.DoesNotContain(Factory.Logs.Entries, e => e.Contains(token, StringComparison.Ordinal));
    }

    [Theory]
    [Trait("Scenario", "BE-T-037")]
    [InlineData(EmailA)]
    [InlineData("nobody@example.test")]
    public async Task Forgot_FourthRequestForOneIdentifierInAnHour_IsRateLimited(string identifier)
    {
        for (var i = 0; i < 3; i++)
        {
            using var allowed = await ForgotAsync(identifier);
            Assert.Equal(HttpStatusCode.Accepted, allowed.StatusCode);
        }

        using var limited = await ForgotAsync(" " + identifier.ToUpperInvariant());

        await AssertProblemAsync(limited, 429, "rate-limited");
        Assert.True(limited.Headers.RetryAfter!.Delta > TimeSpan.Zero);
    }

    [Fact]
    [Trait("Scenario", "BE-T-037")]
    public async Task Forgot_EleventhRequestFromOneAddress_IsRateLimited()
    {
        for (var i = 0; i < 10; i++)
        {
            using var allowed = await ForgotAsync($"nobody{i}@example.test");
            Assert.Equal(HttpStatusCode.Accepted, allowed.StatusCode);
        }

        using var limited = await ForgotAsync("one.more@example.test");

        await AssertProblemAsync(limited, 429, "rate-limited");
    }

    [Fact]
    [Trait("Scenario", "BE-T-038")]
    public async Task Reset_WithValidToken_NewPasswordWorks_OldIsRefused_AllSessionsEnd()
    {
        var web = await SignInAsync(EmailA);
        var phone = await SignInAsync(EmailA, mobile: true);
        for (var i = 0; i < 5; i++)
        {
            (await LoginResponseAsync(EmailA, "wrong-phrase-123")).Dispose();
        }

        var token = await RequestResetAsync(EmailA);

        using var response = await ResetAsync(token, NewPhrase);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(0, await ActiveSessionCountAsync(AshaId));
        Assert.Equal(UserSession.ReasonPasswordReset, (await SessionRowAsync(web.SessionId)).RevokeReason);
        using var refresh = await RefreshAsync(phone);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        // The reset also lifts the lock.
        using var newOne = await LoginResponseAsync(EmailA, NewPhrase);
        Assert.Equal(HttpStatusCode.OK, newOne.StatusCode);
        using var oldOne = await LoginResponseAsync(EmailA);
        await AssertProblemAsync(oldOne, 401, "invalid-credentials");
    }

    [Fact]
    [Trait("Scenario", "BE-T-039")]
    public async Task Reset_ExpiredUsedSupersededOrUnknownToken_Returns400InvalidResetToken()
    {
        var superseded = await RequestResetAsync(EmailA);
        var used = await RequestResetAsync(EmailA);
        using (var ok = await ResetAsync(used, NewPhrase))
        {
            Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);
        }

        var expired = await RequestResetAsync(EmailB);
        Advance(TimeSpan.FromMinutes(30));

        foreach (var token in new[] { superseded, used, expired, "unknown-token-000000000000000000" })
        {
            using var response = await ResetAsync(token, "yet-another-phrase-7");
            await AssertProblemAsync(response, 400, "invalid-reset-token");
        }
    }

    [Fact]
    [Trait("Scenario", "BE-T-039")]
    public async Task Reset_TokenOfAUserDeactivatedMeanwhile_IsRefused()
    {
        var token = await RequestResetAsync(EmailA);
        await ChangeUserAsync(AshaId, u => u.Deactivate());

        using var response = await ResetAsync(token, NewPhrase);

        await AssertProblemAsync(response, 400, "invalid-reset-token");
    }

    [Fact]
    [Trait("Scenario", "BE-T-039")]
    public async Task Reset_SameTokenTwiceAtOnce_WorksOnce()
    {
        var token = await RequestResetAsync(EmailA);

        var responses = await Task.WhenAll(ResetAsync(token, NewPhrase), ResetAsync(token, "yet-another-phrase-7"));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.BadRequest);
        Array.ForEach(responses, r => r.Dispose());
    }

    [Fact]
    [Trait("Scenario", "BE-T-038")]
    public async Task Reset_FailedLoginsWhileItRuns_DoNotBurnTheLink()
    {
        var token = await RequestResetAsync(EmailA);
        using var gate = new Gate();
        Factory.Hasher.BeforeHash = _ => gate.Wait();
        var reset = ResetAsync(token, NewPhrase);
        await gate.Entered;
        // The user row changes after the reset has read it.
        for (var i = 0; i < 2; i++)
        {
            (await LoginResponseAsync(EmailA, "wrong-phrase-123")).Dispose();
        }

        gate.Release();
        using var response = await reset;

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(0, (await UserRowAsync(AshaId)).FailedLoginCount);
        using var login = await LoginResponseAsync(EmailA, NewPhrase);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    [Trait("Scenario", "BE-T-038")]
    public async Task Reset_FailureAfterThePasswordIsSaved_RollsEverythingBack()
    {
        var session = await SignInAsync(EmailA);
        var token = await RequestResetAsync(EmailA);
        var before = (await UserRowAsync(AshaId)).PasswordHash;
        // Revoking the sessions is the step after saving the password: make the database refuse it.
        await SqlAsync("""
            create function refuse_revoke() returns trigger language plpgsql as $$ begin raise exception 'refused by the test'; end $$;
            create trigger trg_refuse_revoke before update on user_sessions for each row
                when (new.revoke_reason = 'password-reset') execute function refuse_revoke();
            """);

        using (var failed = await ResetAsync(token, NewPhrase))
        {
            Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        }

        Assert.Equal(before, (await UserRowAsync(AshaId)).PasswordHash);
        Assert.Null((await SessionRowAsync(session.SessionId)).RevokedAt);
        await SqlAsync("drop trigger trg_refuse_revoke on user_sessions;");
        using var again = await ResetAsync(token, NewPhrase);
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        Assert.Equal(0, await ActiveSessionCountAsync(AshaId));
    }

    [Fact]
    [Trait("Scenario", "BE-T-040")]
    public async Task Change_FailedLoginWhileItRuns_IsRetriedAndSucceeds()
    {
        var session = await SignInAsync(EmailA);
        using var gate = new Gate();
        Factory.Hasher.BeforeHash = _ => gate.Wait();
        var change = SendAsAsync(session, HttpMethod.Post, "/v1/auth/change-password", ChangeBody(Phrase, NewPhrase));
        await gate.Entered;
        (await LoginResponseAsync(EmailA, "wrong-phrase-123")).Dispose();
        gate.Release();

        using var response = await change;

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(0, (await UserRowAsync(AshaId)).FailedLoginCount);
    }

    [Fact]
    [Trait("Scenario", "BE-T-040")]
    public async Task Change_AccountLockedByOthersWhileItRuns_Returns429AndKeepsPasswordAndLock()
    {
        var session = await SignInAsync(EmailA);
        var before = (await UserRowAsync(AshaId)).PasswordHash;
        using var gate = new Gate();
        Factory.Hasher.BeforeHash = _ => gate.Wait();
        var change = SendAsAsync(session, HttpMethod.Post, "/v1/auth/change-password", ChangeBody(Phrase, NewPhrase));
        await gate.Entered;
        for (var i = 0; i < 5; i++)
        {
            (await LoginResponseAsync(EmailA, "wrong-phrase-123")).Dispose();
        }

        gate.Release();
        using var response = await change;

        await AssertProblemAsync(response, 429, "login-locked");
        var user = await UserRowAsync(AshaId);
        Assert.Equal(before, user.PasswordHash);
        Assert.True(user.IsLockedOut(Factory.Clock.UtcNow));
    }

    [Fact]
    [Trait("Scenario", "BE-T-040")]
    public async Task Change_NewPasswordRefusedAfterACorrectCurrentOne_DoesNotCountAsAFailure()
    {
        var session = await SignInAsync(EmailA);
        for (var i = 0; i < 6; i++)
        {
            using var refused = await SendAsAsync(session, HttpMethod.Post, "/v1/auth/change-password", ChangeBody(Phrase, EmailA));
            await AssertProblemAsync(refused, 400, "validation-failed");
        }

        var user = await UserRowAsync(AshaId);
        Assert.Equal(0, user.FailedLoginCount);
        Assert.Null(user.LockoutUntil);
    }

    [Fact]
    [Trait("Scenario", "BE-008")]
    public async Task Login_ResetCommitsBetweenTheCheckAndTheSave_Returns401WithoutASession()
    {
        var token = await RequestResetAsync(EmailA);
        // The password change time must differ from the one the sign-in reads.
        Advance(TimeSpan.FromMinutes(1));
        using var gate = new Gate();
        HoldFirstCheckOfTheOldPassword(gate);
        var login = LoginResponseAsync(EmailA);
        await gate.Entered;
        using (var reset = await ResetAsync(token, NewPhrase))
        {
            Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        }

        gate.Release();
        using var response = await login;

        await AssertProblemAsync(response, 401, "invalid-credentials");
        Assert.Equal(0, await SessionCountAsync(AshaId));
    }

    [Fact]
    [Trait("Scenario", "BE-008")]
    public async Task Login_ChangeCommitsBetweenTheCheckAndTheSave_Returns401WithoutASession()
    {
        var current = await SignInAsync(EmailA);
        Advance(TimeSpan.FromMinutes(1));
        using var gate = new Gate();
        HoldFirstCheckOfTheOldPassword(gate);
        var login = LoginResponseAsync(EmailA);
        await gate.Entered;
        using (var change = await SendAsAsync(current, HttpMethod.Post, ChangePath, ChangeBody(Phrase, NewPhrase)))
        {
            Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
        }

        gate.Release();
        using var response = await login;

        await AssertProblemAsync(response, 401, "invalid-credentials");
        // Only the session that changed the password.
        Assert.Equal(1, await SessionCountAsync(AshaId));
    }

    [Fact]
    [Trait("Scenario", "BE-008")]
    public async Task Login_UserDeactivatedBetweenTheCheckAndTheSave_Returns403WithoutASession()
    {
        using var gate = new Gate();
        HoldFirstCheckOfTheOldPassword(gate);
        var login = LoginResponseAsync(EmailA);
        await gate.Entered;
        await ChangeUserAsync(AshaId, u => u.Deactivate());
        gate.Release();
        using var response = await login;

        await AssertProblemAsync(response, 403, "account-inactive");
        Assert.Equal(0, await SessionCountAsync(AshaId));
    }

    [Fact]
    [Trait("Scenario", "BE-010")]
    public async Task Change_FailureAfterThePasswordIsSaved_RollsEverythingBack()
    {
        var current = await SignInAsync(EmailA);
        var phone = await SignInAsync(EmailA, mobile: true);
        var before = (await UserRowAsync(AshaId)).PasswordHash;
        // Revoking the other sessions is the step after saving the password: make the database refuse it.
        await SqlAsync("""
            create function refuse_revoke() returns trigger language plpgsql as $$ begin raise exception 'refused by the test'; end $$;
            create trigger trg_refuse_revoke before update on user_sessions for each row
                when (new.revoke_reason = 'password-changed') execute function refuse_revoke();
            """);

        using (var failed = await SendAsAsync(current, HttpMethod.Post, ChangePath, ChangeBody(Phrase, NewPhrase)))
        {
            Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        }

        Assert.Equal(before, (await UserRowAsync(AshaId)).PasswordHash);
        Assert.Null((await SessionRowAsync(phone.SessionId)).RevokedAt);
        await SqlAsync("drop trigger trg_refuse_revoke on user_sessions;");
        using var again = await SendAsAsync(current, HttpMethod.Post, ChangePath, ChangeBody(Phrase, NewPhrase));
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        Assert.Equal(1, await ActiveSessionCountAsync(AshaId));
    }

    /// <summary>Holds the first check of <c>Phrase</c> (the sign-in under test) at the gate; later checks pass.</summary>
    private void HoldFirstCheckOfTheOldPassword(Gate gate)
    {
        var held = 0;
        Factory.Hasher.BeforeVerify = password =>
        {
            if (password == Phrase && Interlocked.Exchange(ref held, 1) == 0)
            {
                gate.Wait();
            }
        };
    }

    private Task<int> SessionCountAsync(Guid userId) => InScopeAsync(s =>
        s.GetRequiredService<TestDbContext>().UserSessions.CountAsync(x => x.UserId == userId));

    private Task SqlAsync(string sql) => InScopeAsync(services =>
        services.GetRequiredService<TestDbContext>().Database.ExecuteSqlRawAsync(sql));

    [Theory]
    [Trait("Scenario", "BE-010")]
    [InlineData(EmailA)]
    [InlineData("9800000001")]
    [InlineData("short")]
    public async Task Reset_PasswordRefusedByThePolicy_IsAFieldError_AndTheLinkStaysUsable(string refused)
    {
        var token = await RequestResetAsync(EmailA);

        using var response = await ResetAsync(token, refused);

        await AssertProblemAsync(response, 400, "validation-failed");
        Assert.True((await ReadJsonAsync(response)).GetProperty("errors").TryGetProperty("newPassword", out _));
        using var retry = await ResetAsync(token, NewPhrase);
        Assert.Equal(HttpStatusCode.NoContent, retry.StatusCode);
    }

    [Fact]
    [Trait("Scenario", "BE-010")]
    public async Task Invite_LinkSetsTheFirstPassword_ActivatesTheUser_AndLasts72Hours()
    {
        var invited = await AddUserAsync(CompanyA, RoleKind.Staff, "Ivy Invited", "ivy@example.test", null, activate: false);
        await InScopeAsync(s => s.GetRequiredService<PasswordService>().SendInviteAsync(invited, CancellationToken.None));
        var email = Assert.Single(Factory.Emails.Sent);
        Assert.Equal(EmailTemplate.Invite, email.Template);
        Advance(TimeSpan.FromHours(71));

        using var response = await ResetAsync(email.Link.AbsoluteUri[LinkPrefix.Length..], NewPhrase);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(UserStatus.Active, (await UserRowAsync(invited)).Status);
        using var login = await LoginResponseAsync("ivy@example.test", NewPhrase);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    [Trait("Scenario", "BE-010")]
    public async Task Reset_EleventhRequestFromOneAddress_IsRateLimited()
    {
        for (var i = 0; i < 10; i++)
        {
            (await ResetAsync("unknown-token-000000000000000000", NewPhrase)).Dispose();
        }

        using var limited = await ResetAsync("unknown-token-000000000000000000", NewPhrase);

        await AssertProblemAsync(limited, 429, "rate-limited");
    }

    [Fact]
    [Trait("Scenario", "BE-T-040")]
    public async Task Change_WrongCurrentPassword_Returns422_AndCountsTowardsTheLock()
    {
        var session = await SignInAsync(EmailA);
        var wrong = ChangeBody("wrong-phrase-123", NewPhrase);
        for (var i = 0; i < 5; i++)
        {
            using var refused = await SendAsAsync(session, HttpMethod.Post, ChangePath, wrong);
            await AssertProblemAsync(refused, 422, "invalid-current-password");
        }

        using var locked = await SendAsAsync(session, HttpMethod.Post, ChangePath, ChangeBody(Phrase, NewPhrase));

        await AssertProblemAsync(locked, 429, "login-locked");
        Assert.True(locked.Headers.RetryAfter!.Delta > TimeSpan.Zero);
    }

    [Fact]
    [Trait("Scenario", "BE-T-040")]
    public async Task Change_RightCurrentPassword_Returns204_EndsOtherSessions_KeepsTheCurrent()
    {
        var current = await SignInAsync(EmailA);
        var phone = await SignInAsync(EmailA, mobile: true);

        using var response = await SendAsAsync(current, HttpMethod.Post, ChangePath, ChangeBody(Phrase, NewPhrase));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var listed = Assert.Single(await SessionsOfAsync(current));
        Assert.Equal(current.SessionId, listed.GetProperty("id").GetGuid());
        Assert.Equal(UserSession.ReasonPasswordChanged, (await SessionRowAsync(phone.SessionId)).RevokeReason);
        using var kept = await RefreshAsync(current);
        Assert.Equal(HttpStatusCode.OK, kept.StatusCode);
        using var ended = await RefreshAsync(phone);
        Assert.Equal(HttpStatusCode.Unauthorized, ended.StatusCode);
        using var login = await LoginResponseAsync(EmailA, NewPhrase);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    private async Task<HttpResponseMessage> ForgotAsync(string identifier)
    {
        using var client = Anonymous();
        return await client.PostAsJsonAsync("/v1/auth/forgot", new { identifier });
    }

    private async Task<string> RequestResetAsync(string email)
    {
        using var response = await ForgotAsync(email);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return Factory.Emails.Sent[^1].Link.AbsoluteUri[LinkPrefix.Length..];
    }

    private async Task<HttpResponseMessage> ResetAsync(string token, string newPassword)
    {
        using var client = Anonymous();
        return await client.PostAsJsonAsync("/v1/auth/reset", new { token, newPassword });
    }

    private Task<List<PasswordResetToken>> TokensAsync() => InScopeAsync(s =>
        s.GetRequiredService<TestDbContext>().PasswordResetTokens.AsNoTracking().ToListAsync());
}
