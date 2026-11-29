using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Application.Auth;
using Kalgee.Application.Users;
using Kalgee.Domain.Companies;
using Kalgee.Domain.Users;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

namespace Kalgee.IntegrationTests.Auth;

/// <summary>A signed-in device: what the login or refresh answer gave the client.</summary>
public sealed record SignedIn(string AccessToken, string RefreshToken, Guid SessionId, bool IsWeb);

/// <summary>
/// Two companies with one active user each (dummy data), signed in through the real endpoints with real tokens and sessions.
/// </summary>
public abstract class AuthTestBase : ApiTestBase
{
    protected const string Phrase = "correct-horse-battery";
    protected const string NewPhrase = "another-long-phrase-42";
    protected const string EmailA = "asha.admin@example.test";
    protected const string MobileA = "+919800000001";
    protected const string EmailB = "bharat.staff@example.test";
    protected const string MobileB = "+919800000002";
    protected const string CookieName = "__Secure-kalgee_rt";

    protected AuthTestBase(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected Guid AshaId { get; private set; }

    protected Guid BharatId { get; private set; }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await InScopeAsync(async services =>
        {
            var db = services.GetRequiredService<TestDbContext>();
            foreach (var (id, name, pan) in new[] { (CompanyA, "Alpha Foods", "ALPHA0001A"), (CompanyB, "Beta Traders", "BETAT0002B") })
            {
                var company = TestCompanies.New(name, CompanyStatus.Active, "24", pan);
                db.Entry(company).Property(c => c.Id).CurrentValue = id;
                db.Companies.Add(company);
            }

            await db.SaveChangesAsync();
        });
        AshaId = await AddUserAsync(CompanyA, RoleKind.CompanyAdmin, "Asha Admin", EmailA, MobileA);
        BharatId = await AddUserAsync(CompanyB, RoleKind.Staff, "Bharat Staff", EmailB, MobileB);
    }

    protected async Task InScopeAsync(Func<IServiceProvider, Task> action)
    {
        using var scope = Factory.Services.CreateScope();
        await action(scope.ServiceProvider);
    }

    protected async Task<T> InScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        using var scope = Factory.Services.CreateScope();
        return await action(scope.ServiceProvider);
    }

    /// <summary>A company user: active with <see cref="Phrase"/> as the password, or still invited without one.</summary>
    protected Task<Guid> AddUserAsync(Guid companyId, RoleKind roleKind, string fullName, string email, string? mobile, bool activate = true) =>
        InScopeAsync(async services =>
        {
            var user = await services.GetRequiredService<UserAccountService>()
                .CreateCompanyUserAsync(companyId, roleKind, fullName, email, mobile, CancellationToken.None);
            if (activate)
            {
                var hash = services.GetRequiredService<IPasswordHasher>().Hash(Phrase);
                user.SetPassword(hash, Factory.Clock.UtcNow, activateInvited: true);
                await services.GetRequiredService<TestDbContext>().SaveChangesAsync();
            }

            return user.Id;
        });

    protected Task ChangeUserAsync(Guid userId, Action<User> change) => InScopeAsync(async services =>
    {
        var db = services.GetRequiredService<TestDbContext>();
        change(await db.Users.IgnoreQueryFilters().SingleAsync(u => u.Id == userId));
        await db.SaveChangesAsync();
    });

    protected Task<User> UserRowAsync(Guid userId) => InScopeAsync(services =>
        services.GetRequiredService<TestDbContext>().Users.IgnoreQueryFilters().AsNoTracking().SingleAsync(u => u.Id == userId));

    protected Task<UserSession> SessionRowAsync(Guid sessionId) => InScopeAsync(services =>
        services.GetRequiredService<TestDbContext>().UserSessions.AsNoTracking().SingleAsync(s => s.Id == sessionId));

    protected Task<int> ActiveSessionCountAsync(Guid userId) => InScopeAsync(services =>
        services.GetRequiredService<TestDbContext>().UserSessions.CountAsync(s => s.UserId == userId && s.RevokedAt == null));

    /// <summary>A client that keeps no cookies: the tests send the refresh cookie themselves (it is Secure, the test server is HTTP).</summary>
    protected HttpClient Anonymous() => Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

    protected HttpClient Bearer(string accessToken)
    {
        var client = Anonymous();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    protected async Task<HttpResponseMessage> LoginResponseAsync(string identifier, string passphrase = Phrase, bool mobile = false, string deviceName = "Chrome on Windows", string? pushToken = null)
    {
        using var client = Anonymous();
        var device = new Dictionary<string, object> { ["name"] = deviceName, ["platform"] = mobile ? "android" : "web" };
        if (pushToken is not null)
        {
            device["pushToken"] = pushToken;
            device["pushProvider"] = "fcm";
        }

        return await client.PostAsJsonAsync("/v1/auth/login", LoginBody(identifier, passphrase, mobile ? "mobile" : "web", device));
    }

    protected static Dictionary<string, object> LoginBody(string identifier, string passphrase, string clientType, object device) => new()
    {
        ["identifier"] = identifier,
        ["password"] = passphrase,
        ["clientType"] = clientType,
        ["device"] = device,
    };

    protected static Dictionary<string, string> ChangeBody(string current, string next) => new()
    {
        ["currentPassword"] = current,
        ["newPassword"] = next,
    };

    protected async Task<SignedIn> SignInAsync(string identifier, string passphrase = Phrase, bool mobile = false, string deviceName = "Chrome on Windows", string? pushToken = null)
    {
        using var response = await LoginResponseAsync(identifier, passphrase, mobile, deviceName, pushToken);
        Assert.True(response.IsSuccessStatusCode, $"Sign-in failed with {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return await ReadSignedInAsync(response);
    }

    protected static async Task<SignedIn> ReadSignedInAsync(HttpResponseMessage response)
    {
        var body = await ReadJsonAsync(response);
        var isWeb = !body.TryGetProperty("refreshToken", out var refresh);
        return new SignedIn(
            body.GetProperty("accessToken").GetString()!,
            isWeb ? CookieValue(response) : refresh.GetString()!,
            body.GetProperty("sessionId").GetGuid(),
            isWeb);
    }

    protected static string SetCookie(HttpResponseMessage response) =>
        response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith(CookieName + "=", StringComparison.Ordinal));

    protected static string CookieValue(HttpResponseMessage response) =>
        Uri.UnescapeDataString(SetCookie(response).Split(';')[0][(CookieName.Length + 1)..]);

    /// <summary>Refresh the way the client of that session does it: cookie plus header for web, body for mobile.</summary>
    protected Task<HttpResponseMessage> RefreshAsync(SignedIn session) =>
        session.IsWeb ? RefreshWithCookieAsync(session.RefreshToken) : RefreshWithBodyAsync(session.RefreshToken);

    protected async Task<HttpResponseMessage> RefreshWithBodyAsync(string refreshToken)
    {
        using var client = Anonymous();
        return await client.PostAsJsonAsync("/v1/auth/refresh", new { refreshToken });
    }

    protected async Task<HttpResponseMessage> RefreshWithCookieAsync(string refreshToken, string? csrfHeader = "kalgee-admin")
    {
        using var client = Anonymous();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/auth/refresh");
        request.Headers.Add("Cookie", $"{CookieName}={refreshToken}");
        if (csrfHeader is not null)
        {
            request.Headers.Add("X-Requested-With", csrfHeader);
        }

        return await client.SendAsync(request);
    }

    protected async Task<HttpResponseMessage> SendAsAsync(SignedIn session, HttpMethod method, string path, object? body = null)
    {
        using var client = Bearer(session.AccessToken);
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        return await client.SendAsync(request);
    }

    protected async Task<List<JsonElement>> SessionsOfAsync(SignedIn session)
    {
        using var response = await SendAsAsync(session, HttpMethod.Get, "/v1/auth/sessions");
        return [.. (await ReadJsonAsync(response)).GetProperty("items").EnumerateArray()];
    }

    /// <summary>A valid access token issued now for an existing session (the one from sign-in expires after 10 minutes).</summary>
    protected async Task<SignedIn> WithFreshAccessTokenAsync(SignedIn session, Guid userId)
    {
        var user = await UserRowAsync(userId);
        var token = Factory.Services.GetRequiredService<ITokenService>().Create(user, session.SessionId, Factory.Clock.UtcNow);
        return session with { AccessToken = token.Value };
    }

    /// <summary>
    /// Sends the request while another, not yet committed, write gives <paramref name="otherSessionId"/> the push token: the
    /// request cannot see it, waits on the unique index and gets the violation when that write commits.
    /// </summary>
    protected async Task<HttpResponseMessage> WhileAnotherWriteTakesThePushTokenAsync(Guid otherSessionId, string token, Func<Task<HttpResponseMessage>> send)
    {
        await using var holder = new NpgsqlConnection(Factory.ConnectionString);
        await holder.OpenAsync();
        await using var transaction = await holder.BeginTransactionAsync();
        await using (var take = new NpgsqlCommand("update user_sessions set push_token = @token, push_provider = 'fcm' where id = @id", holder, transaction))
        {
            take.Parameters.AddWithValue("token", token);
            take.Parameters.AddWithValue("id", otherSessionId);
            Assert.Equal(1, await take.ExecuteNonQueryAsync());
        }

        var request = send();
        await using var observer = new NpgsqlConnection(Factory.ConnectionString);
        await observer.OpenAsync();
        await using var blocked = new NpgsqlCommand("select count(*) from pg_stat_activity where datname = current_database() and wait_event_type = 'Lock'", observer);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while ((long)(await blocked.ExecuteScalarAsync(limit.Token))! == 0)
        {
            Assert.False(request.IsCompleted, "The request did not wait for the other write.");
            await Task.Delay(20, limit.Token);
        }

        await transaction.CommitAsync();
        return await request;
    }

    protected void Advance(TimeSpan time) => Factory.Clock.UtcNow += time;
}
