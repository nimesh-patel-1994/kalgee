using System.Text;

using Kalgee.Application.Auth;
using Kalgee.Application.Common;
using Kalgee.Domain.Users;
using Kalgee.Infrastructure.Security;

using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Kalgee.UnitTests.Auth;

public sealed class Argon2idPasswordHasherTests
{
    private const string Phrase = "correct-horse-battery";
    private static readonly Argon2idPasswordHasher Hasher = new();

    [Fact]
    [Trait("Scenario", "BE-T-021")]
    public void Hash_ProducesAPhcStringWithASaltPerCall_AndVerifies()
    {
        var first = Hasher.Hash(Phrase);
        var second = Hasher.Hash(Phrase);

        Assert.Matches(@"^\$argon2id\$v=19\$m=19456,t=2,p=1\$[A-Za-z0-9+/]{22}\$[A-Za-z0-9+/]{43}$", first);
        Assert.NotEqual(first, second);
        Assert.DoesNotContain(Phrase, first, StringComparison.Ordinal);
        Assert.True(Hasher.Verify(Phrase, first, out var needsRehash));
        Assert.False(needsRehash);
        Assert.False(Hasher.Verify(Phrase + "x", first, out _));
    }

    [Fact]
    [Trait("Scenario", "BE-T-021")]
    public void Verify_HashMadeWithOtherParameters_AsksForARehash()
    {
        // The same algorithm with a smaller memory cost.
        var salt = Encoding.UTF8.GetBytes("0123456789abcdef");
        using var argon = new Konscious.Security.Cryptography.Argon2id(Encoding.UTF8.GetBytes(Phrase)) { Salt = salt, MemorySize = 8192, Iterations = 2, DegreeOfParallelism = 1 };
        var older = $"$argon2id$v=19$m=8192,t=2,p=1${Convert.ToBase64String(salt).TrimEnd('=')}${Convert.ToBase64String(argon.GetBytes(32)).TrimEnd('=')}";

        Assert.True(Hasher.Verify(Phrase, older, out var needsRehash));
        Assert.True(needsRehash);
    }

    [Theory]
    [Trait("Scenario", "BE-T-021")]
    [InlineData("")]
    [InlineData("plain-text")]
    [InlineData("$argon2i$v=19$m=19456,t=2,p=1$MDEyMzQ1Njc4OWFiY2RlZg$MDEyMzQ1Njc4OWFiY2RlZg")]
    [InlineData("$argon2id$v=19$m=999999999,t=2,p=1$MDEyMzQ1Njc4OWFiY2RlZg$MDEyMzQ1Njc4OWFiY2RlZg")]
    [InlineData("$argon2id$v=19$m=19456,t=2,p=1$***$***")]
    public void Verify_DamagedOrForeignHash_IsFalse(string hash) => Assert.False(Hasher.Verify(Phrase, hash, out _));
}

public sealed class JwtTokenTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);

    // Dummy keys built at run time.
    private static readonly AuthOptions Options = new() { SigningKey = new string('k', 48) };

    [Fact]
    [Trait("Scenario", "BE-008")]
    public async Task Validate_OwnToken_IsAccepted_AndCarriesKid()
    {
        var token = Issue(Options);

        Assert.True((await ValidateAsync(token, Now.AddMinutes(1))).IsValid);
        var jwt = new JsonWebToken(token);
        Assert.Equal("HS256", jwt.Alg);
        Assert.Equal("k1", jwt.Kid);
    }

    [Fact]
    [Trait("Scenario", "BE-008")]
    public async Task Validate_ExpiredBeyondTheSkew_IsRefused()
    {
        var token = Issue(Options);

        Assert.True((await ValidateAsync(token, Now.AddMinutes(10).AddSeconds(29))).IsValid);
        Assert.False((await ValidateAsync(token, Now.AddMinutes(10).AddSeconds(31))).IsValid);
    }

    [Theory]
    [Trait("Scenario", "BE-008")]
    [InlineData("audience")]
    [InlineData("issuer")]
    [InlineData("key")]
    public async Task Validate_WrongAudienceIssuerOrKey_IsRefused(string wrong)
    {
        var other = new AuthOptions
        {
            SigningKey = wrong == "key" ? new string('x', 48) : Options.SigningKey,
            Audience = wrong == "audience" ? "someone-else" : Options.Audience,
            Issuer = wrong == "issuer" ? "someone-else" : Options.Issuer,
        };

        Assert.False((await ValidateAsync(Issue(other), Now)).IsValid);
    }

    [Fact]
    [Trait("Scenario", "BE-008")]
    public async Task Validate_TamperedPayload_IsRefused()
    {
        var parts = Issue(Options).Split('.');
        var payload = Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(parts[1])).Replace("\"staff\"", "\"super_admin\"", StringComparison.Ordinal);

        var tampered = $"{parts[0]}.{Base64UrlEncoder.Encode(payload)}.{parts[2]}";

        Assert.False((await ValidateAsync(tampered, Now)).IsValid);
    }

    [Theory]
    [Trait("Scenario", "BE-008")]
    [InlineData(SecurityAlgorithms.HmacSha384)]
    [InlineData(null)]
    public async Task Validate_OtherAlgorithmOrUnsigned_IsRefused(string? algorithm)
    {
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = Options.Issuer,
            Audience = Options.Audience,
            NotBefore = Now.UtcDateTime,
            IssuedAt = Now.UtcDateTime,
            Expires = Now.AddMinutes(10).UtcDateTime,
            SigningCredentials = algorithm is null ? null : new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Options.SigningKey.PadRight(64, 'k'))), algorithm),
        };

        Assert.False((await ValidateAsync(new JsonWebTokenHandler().CreateToken(descriptor), Now)).IsValid);
    }

    [Fact]
    [Trait("Scenario", "BE-008")]
    public void Create_KeyShorterThan256Bits_Throws() =>
        Assert.Throws<InvalidOperationException>(() => Issue(new AuthOptions { SigningKey = new string('k', 31) }));

    private static string Issue(AuthOptions options)
    {
        var user = User.CreateCompanyUser(Guid.NewGuid(), RoleKind.Staff, "Test User", "test@example.test");
        return new JwtTokenService(Microsoft.Extensions.Options.Options.Create(options)).Create(user, Guid.NewGuid(), Now).Value;
    }

    private static Task<TokenValidationResult> ValidateAsync(string token, DateTimeOffset at) =>
        new JsonWebTokenHandler().ValidateTokenAsync(token, JwtTokenService.CreateValidationParameters(Options, new StoppedClock(at)));

    private sealed record StoppedClock(DateTimeOffset UtcNow) : IClock;
}

public sealed class RefreshTokenAndLockoutTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    [Trait("Scenario", "BE-008")]
    public void Create_Returns32RandomBytesAsBase64UrlWithItsSha256()
    {
        var service = new RefreshTokenService();

        var first = service.Create();
        var second = service.Create();

        Assert.Matches("^[A-Za-z0-9_-]{43}$", first.Value);
        Assert.NotEqual(first.Value, second.Value);
        Assert.Equal(32, first.Hash.Length);
        Assert.Equal(first.Hash, service.Hash(first.Value));
    }

    [Fact]
    [Trait("Scenario", "BE-T-026")]
    public void UnknownIdentifier_LocksOnTheFifthFailureForFifteenMinutes()
    {
        using var cache = new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions());
        var lockout = new UnknownIdentifierLockout(cache);

        var locked = Enumerable.Range(0, 5).Select(_ => Attempt("nobody@example.test", Now)).ToList();

        Assert.Equal([(0, false), (0, false), (0, false), (0, false), (0, true)], locked);
        Assert.Equal((900, false), Attempt("nobody@example.test", Now));
        Assert.Equal((0, false), Attempt("other@example.test", Now));
        Assert.Equal((0, false), Attempt("nobody@example.test", Now.AddMinutes(15)));

        (int SecondsLeft, bool LockedNow) Attempt(string identifier, DateTimeOffset at) =>
            (lockout.TryRegisterAttempt(identifier, at, out var lockedNow), lockedNow);
    }

    [Theory]
    [Trait("Scenario", "BE-T-026")]
    [InlineData(14, true)]
    [InlineData(15, false)]
    public void UnknownIdentifier_CountStartsAgainOnlyAfterFifteenQuietMinutes(int quietMinutes, bool locks)
    {
        using var cache = new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions());
        var lockout = new UnknownIdentifierLockout(cache);
        for (var i = 0; i < 4; i++)
        {
            lockout.TryRegisterAttempt("nobody@example.test", Now, out _);
        }

        lockout.TryRegisterAttempt("nobody@example.test", Now.AddMinutes(quietMinutes), out var lockedNow);

        Assert.Equal(locks, lockedNow);
    }
}
