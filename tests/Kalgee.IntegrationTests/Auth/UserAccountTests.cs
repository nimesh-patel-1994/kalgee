using Kalgee.Application.Common.Errors;
using Kalgee.Application.Users;
using Kalgee.Domain.Users;
using Kalgee.Infrastructure.Seed;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using Npgsql;

namespace Kalgee.IntegrationTests.Auth;

public sealed class UserAccountTests : AuthTestBase
{
    private const string OwnerEmail = "owner@example.test";

    public UserAccountTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-021")]
    public async Task UsersTable_AfterSettingPasswords_HoldsOnlyArgon2idStringsAndNoPlaintext()
    {
        await using var connection = new NpgsqlConnection(Factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "select password_hash, row_to_json(users)::text from users";
        await using var reader = await command.ExecuteReaderAsync();
        var rows = 0;
        while (await reader.ReadAsync())
        {
            rows++;
            Assert.StartsWith("$argon2id$v=19$m=19456,t=2,p=1$", reader.GetString(0), StringComparison.Ordinal);
            Assert.DoesNotContain(Phrase, reader.GetString(1), StringComparison.Ordinal);
        }

        Assert.Equal(2, rows);
    }

    [Theory]
    [Trait("Scenario", "BE-T-023")]
    [InlineData("  ASHA.Admin@Example.TEST ", "9800000077", "email-taken")]
    [InlineData("someone.else@example.test", "+91 98000 00001", "mobile-taken")]
    public async Task Create_SecondUserWithSameIdentifierInAnyCompany_IsRefused(string email, string mobile, string code)
    {
        var refused = await Assert.ThrowsAsync<ConflictException>(() => AddUserAsync(CompanyB, RoleKind.Staff, "Dup User", email, mobile));

        Assert.Equal(code, refused.Code);
    }

    [Fact]
    [Trait("Scenario", "BE-T-023")]
    public async Task Create_TwoUsersWithTheSameEmailAtOnce_OnlyOneIsStored()
    {
        var attempts = Enumerable.Range(0, 2)
            .Select(_ => AddUserAsync(CompanyA, RoleKind.Staff, "Race User", "race@example.test", null, activate: false))
            .ToList();

        var outcomes = await Task.WhenAll(attempts.Select(async attempt =>
        {
            try
            {
                await attempt;
                return "created";
            }
            catch (ConflictException ex)
            {
                return ex.Code;
            }
        }));

        Assert.Equal(["created", "email-taken"], outcomes.Order());
    }

    [Fact]
    [Trait("Scenario", "BE-007")]
    public async Task Create_InvalidMobile_IsAFieldError()
    {
        var refused = await Assert.ThrowsAsync<ValidationFailedException>(() => AddUserAsync(CompanyA, RoleKind.Staff, "Bad Mobile", "bad@example.test", "12345"));

        Assert.Contains("mobile", refused.Errors.Keys);
    }

    [Fact]
    [Trait("Scenario", "BE-007")]
    public async Task Seed_Configured_CreatesTheSuperAdminOnceAndThatUserSignsInWithoutACompany()
    {
        Assert.Equal(SeedOutcome.Created, await SeedAsync(OwnerEmail, Phrase));
        Assert.Equal(SeedOutcome.AlreadyPresent, await SeedAsync("OWNER@example.test", NewPhrase));

        var owner = await InScopeAsync(s => s.GetRequiredService<TestDbContext>().Users.IgnoreQueryFilters().AsNoTracking().SingleAsync(u => u.Email == OwnerEmail));
        Assert.Null(owner.CompanyId);
        Assert.Equal(RoleKind.SuperAdmin, owner.RoleKind);

        using var response = await LoginResponseAsync(OwnerEmail);
        var body = await ReadJsonAsync(response);
        Assert.Equal("super_admin", body.GetProperty("user").GetProperty("roleKind").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, body.GetProperty("user").GetProperty("company").ValueKind);
        var claims = new Microsoft.IdentityModel.JsonWebTokens.JsonWebToken(body.GetProperty("accessToken").GetString());
        Assert.False(claims.TryGetClaim("cid", out _));
        Assert.Equal("super_admin", claims.GetClaim("rk").Value);
    }

    [Theory]
    [Trait("Scenario", "BE-007")]
    [InlineData("", "", SeedOutcome.NotConfigured)]
    [InlineData(OwnerEmail, "", SeedOutcome.NotConfigured)]
    [InlineData(OwnerEmail, "short", SeedOutcome.Refused)]
    [InlineData("not-an-email", Phrase, SeedOutcome.Refused)]
    public async Task Seed_MissingOrInvalidConfiguration_CreatesNobody(string email, string passphrase, SeedOutcome expected)
    {
        Assert.Equal(expected, await SeedAsync(email, passphrase));

        Assert.Equal(2, await InScopeAsync(s => s.GetRequiredService<TestDbContext>().Users.IgnoreQueryFilters().CountAsync()));
        Assert.DoesNotContain(Factory.Logs.Entries, e => e.Contains(Phrase, StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Scenario", "BE-007")]
    public async Task ApiStart_WithSeedConfiguration_CreatesTheSuperAdmin()
    {
        var connectionString = Factory.ConnectionString;
        await using var restarted = new ApiFactory(connectionString);
        restarted.Settings["Seed:SuperAdmin:Email"] = OwnerEmail;
        restarted.Settings["Seed:SuperAdmin:Password"] = Phrase;

        using var client = restarted.CreateClient();

        Assert.True(await InScopeAsync(s => s.GetRequiredService<TestDbContext>().Users.IgnoreQueryFilters().AnyAsync(u => u.Email == OwnerEmail)));
    }

    private Task<SeedOutcome> SeedAsync(string email, string passphrase) => InScopeAsync(services =>
    {
        var options = Options.Create(new SuperAdminSeedOptions { Email = email, Password = passphrase }); // secret-scan:ignore (test variable)
        var seeder = new SuperAdminSeeder(
            services.GetRequiredService<TestDbContext>(),
            services.GetRequiredService<UserAccountService>(),
            options,
            NullLogger<SuperAdminSeeder>.Instance);
        return seeder.SeedAsync(CancellationToken.None);
    });
}
