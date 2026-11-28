using System.Net;
using System.Security.Cryptography;
using System.Text;

using Kalgee.IntegrationTests.TestSupport;

using Konscious.Security.Cryptography;

namespace Kalgee.IntegrationTests.Auth;

/// <summary>
/// What may and may not happen to the stored password while a change-password request is between its check and its save:
/// a re-hash of the same password by a sign-in must not refuse the change, a real replacement must.
/// </summary>
public sealed class PasswordChangeRaceTests : AuthTestBase
{
    private const string ChangePath = "/v1/auth/change-password";
    private const string OtherPhrase = "a-third-long-phrase-77";

    public PasswordChangeRaceTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-040")]
    public async Task Change_SignInRehashesTheSamePasswordWhileItRuns_Succeeds()
    {
        var current = await SignInAsync(EmailA);
        var oldHash = HashWithOldParameters(Phrase);
        await ChangeUserAsync(AshaId, u => u.UpgradePasswordHash(oldHash));
        using var gate = HoldTheHashOf(NewPhrase);
        var change = SendAsAsync(current, HttpMethod.Post, ChangePath, ChangeBody(Phrase, NewPhrase));
        await gate.Entered;

        using (var login = await LoginResponseAsync(EmailA))
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        var rehashed = (await UserRowAsync(AshaId)).PasswordHash;
        Assert.NotEqual(oldHash, rehashed);
        gate.Release();
        using var response = await change;

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        // The sign-in that ran meanwhile is one of the "other sessions".
        Assert.Equal(1, await ActiveSessionCountAsync(AshaId));
        using var withOld = await LoginResponseAsync(EmailA);
        Assert.Equal(HttpStatusCode.Unauthorized, withOld.StatusCode);
        using var withNew = await LoginResponseAsync(EmailA, NewPhrase);
        Assert.Equal(HttpStatusCode.OK, withNew.StatusCode);
    }

    [Fact]
    [Trait("Scenario", "BE-T-040")]
    public async Task Change_AnotherChangeCommitsWhileItRuns_Returns422AndKeepsTheOtherPassword()
    {
        var first = await SignInAsync(EmailA);
        var second = await SignInAsync(EmailA);
        Advance(TimeSpan.FromMinutes(1));
        using var gate = HoldTheHashOf(NewPhrase);
        var change = SendAsAsync(first, HttpMethod.Post, ChangePath, ChangeBody(Phrase, NewPhrase));
        await gate.Entered;

        using (var winner = await SendAsAsync(second, HttpMethod.Post, ChangePath, ChangeBody(Phrase, OtherPhrase)))
        {
            Assert.Equal(HttpStatusCode.NoContent, winner.StatusCode);
        }

        var stored = (await UserRowAsync(AshaId)).PasswordHash;
        gate.Release();
        using var response = await change;

        await AssertProblemAsync(response, 422, "invalid-current-password");
        Assert.Equal(stored, (await UserRowAsync(AshaId)).PasswordHash);
        // The refused request ends nothing: the session that made the winning change is still the active one.
        Assert.Null((await SessionRowAsync(second.SessionId)).RevokedAt);
        using var login = await LoginResponseAsync(EmailA, OtherPhrase);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    private Gate HoldTheHashOf(string password)
    {
        var gate = new Gate();
        Factory.Hasher.BeforeHash = hashed =>
        {
            if (hashed == password)
            {
                gate.Wait();
            }
        };
        return gate;
    }

    /// <summary>A valid Argon2id hash with weaker costs than the current ones, so sign-in re-hashes it.</summary>
    private static string HashWithOldParameters(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        using var argon = new Argon2id(Encoding.UTF8.GetBytes(password)) { Salt = salt, MemorySize = 8192, Iterations = 1, DegreeOfParallelism = 1 };
        return $"$argon2id$v=19$m=8192,t=1,p=1${Convert.ToBase64String(salt).TrimEnd('=')}${Convert.ToBase64String(argon.GetBytes(32)).TrimEnd('=')}";
    }
}
