using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Kalgee.Application.Common.Errors;
using Kalgee.Application.Secrets;
using Kalgee.Infrastructure.Email;
using Kalgee.IntegrationTests.Companies;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

using Npgsql;

namespace Kalgee.IntegrationTests.Platform;

/// <summary>The secret store and the platform settings (TS-011 steps 1 and 2, SEC-BE-012). Every key is random test data.</summary>
[Trait("Batch", "WB-1.2.3")]
public sealed class SecretStoreTests : CompanyTestBase
{
    private const string Settings = "/v1/platform/settings";

    private readonly string _masterKey = NewMasterKey();

    public SecretStoreTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected override void Configure(ApiFactory factory)
    {
        base.Configure(factory);
        factory.Settings["Secrets:MasterKey"] = _masterKey;
    }

    [Fact]
    [Trait("Scenario", "BE-T-087")]
    public async Task ASavedKey_IsShownMasked_AndIsNowhereInClearText()
    {
        var platform = await AsAsync(SuperAdminId);
        var value = Random(); // secret-scan:ignore (random)

        var saved = await SaveSecretAsync(platform, "razorpayKeySecret", value, version: 0);

        foreach (var answer in new[] { saved, await ExpectAsync(platform.GetAsync(Settings), HttpStatusCode.OK) })
        {
            Assert.DoesNotContain(value, answer.GetRawText(), StringComparison.Ordinal);
            var states = answer.GetProperty("secrets").EnumerateArray().ToDictionary(s => s.GetProperty("name").GetString()!);
            Assert.Equal(7, states.Count);
            var state = states["razorpayKeySecret"];
            Assert.Equal((true, value[^4..]), (state.GetProperty("configured").GetBoolean(), state.GetProperty("last4").GetString()));
            Assert.False(states["smtpPassword"].GetProperty("configured").GetBoolean());
            Assert.Equal(1, answer.GetProperty("version").GetInt64());
        }

        // Everything the database holds, read directly as text and as the hexadecimal form of the bytes.
        var everything = await DatabaseTextAsync();
        Assert.Contains("razorpayKeySecret", everything, StringComparison.Ordinal);
        Assert.DoesNotContain(value, everything, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToHexStringLower(Encoding.UTF8.GetBytes(value)), everything, StringComparison.Ordinal);
        Assert.DoesNotContain(_masterKey, everything, StringComparison.Ordinal);
        var first = await RowAsync("razorpayKeySecret");
        Assert.Equal((12, 16, 1, value.Length), (first.Nonce.Length, first.Tag.Length, first.KeyVersion, first.Ciphertext.Length));
        var audit = Assert.Single(await AuditRowsAsync(), a => a.EntityType == "secretValue");
        Assert.Equal(("create", SuperAdminId), (audit.Action, audit.ActorUserId));
        Assert.DoesNotContain(value[^4..], audit.Changes!, StringComparison.Ordinal);

        // Writing the same value again uses a new nonce.
        await SaveSecretAsync(platform, "razorpayKeySecret", value, version: 1);
        var second = await RowAsync("razorpayKeySecret");
        Assert.NotEqual(first.Nonce, second.Nonce);
        Assert.NotEqual(first.Ciphertext, second.Ciphertext);
        Assert.Equal(value, await ReadAsync("razorpayKeySecret"));
        Assert.Contains(Factory.Logs.Entries, e => e.Contains("used (key version", StringComparison.Ordinal));
        foreach (var hidden in new[] { value, _masterKey })
        {
            Assert.DoesNotContain(Factory.Logs.Entries, e => e.Contains(hidden, StringComparison.Ordinal));
        }
    }

    [Fact]
    [Trait("Scenario", "BE-T-087")]
    public async Task AShortValue_ShowsNoCharacters()
    {
        var platform = await AsAsync(SuperAdminId);

        var saved = await SaveSecretAsync(platform, "smsApiKey", "abcd1234", version: 0); // secret-scan:ignore (dummy)

        var state = saved.GetProperty("secrets").EnumerateArray().Single(s => s.GetProperty("name").GetString() == "smsApiKey");
        Assert.True(state.GetProperty("configured").GetBoolean());
        Assert.True(!state.TryGetProperty("last4", out var last4) || last4.ValueKind == JsonValueKind.Null);
    }

    [Fact]
    [Trait("Scenario", "BE-T-087")]
    public async Task AnotherMasterKey_OrAMovedRow_DoesNotDecrypt()
    {
        var platform = await AsAsync(SuperAdminId);
        await SaveSecretAsync(platform, "smsApiKey", Random(), version: 0);
        await SaveSecretAsync(platform, "whatsappApiKey", Random(), version: 1);

        await Assert.ThrowsAnyAsync<CryptographicException>(() => InScopeAsync(services => new SecretStore(
                services.GetRequiredService<TestDbContext>(),
                Options.Create(new SecretsOptions { MasterKey = NewMasterKey() }),
                NullLogger<SecretStore>.Instance)
            .ReadAsync("platform", "smsApiKey", CancellationToken.None)));

        // The scope and the name are part of what is authenticated.
        await Factory.ExecuteAsOwnerAsync("""
            update secret_values t set ciphertext = s.ciphertext, nonce = s.nonce, tag = s.tag
            from secret_values s where t.name = 'whatsappApiKey' and s.name = 'smsApiKey'
            """);
        await Assert.ThrowsAnyAsync<CryptographicException>(() => ReadAsync("whatsappApiKey"));
        Assert.NotNull(await ReadAsync("smsApiKey"));
        Assert.Null(await ReadAsync("smtpPassword"));
    }

    [Theory]
    [Trait("Scenario", "BE-T-087")]
    [InlineData("")]
    [InlineData("not base64 at all")]
    [InlineData("c2hvcnQ=")]
    public async Task AnUnusableMasterKey_ConfiguresNoStore(string masterKey) => await InScopeAsync(async services =>
    {
        var store = new SecretStore(
            services.GetRequiredService<TestDbContext>(), Options.Create(new SecretsOptions { MasterKey = masterKey }), NullLogger<SecretStore>.Instance);

        Assert.False(store.IsConfigured);
        var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => store.SetAsync("platform", "smsApiKey", Random(), CancellationToken.None));
        Assert.Equal("secret-store-not-configured", refused.Code);
        return true;
    });

    [Fact]
    [Trait("Scenario", "BE-T-087")]
    public async Task EverySection_IsSavedOnItsOwn_AndEmailSettingsReplaceTheConfiguredServer()
    {
        var platform = await AsAsync(SuperAdminId);
        Assert.Null(await SmtpAsync());
        var password = Random(); // secret-scan:ignore (random)

        var first = await ExpectAsync(
            platform.PutAsJsonAsync(Settings, new
            {
                version = 0,
                email = new { host = " mail.example.test ", port = 587, from = "no-reply@example.test", user = "mailer" },
                sms = new { provider = "dummy-sms", senderId = "KALGEE" },
                whatsapp = new { provider = "dummy-chat", baseUrl = "https://chat.example.test/api" },
                storageProvider = "local",
                bankVerification = new { provider = "dummy-bank" },
                taxTemplates = new[] { new { name = "GST 18", rate = 18m }, new { name = "Nil", rate = 0m } },
                retentionDays = 120,
                secrets = new[] { new { name = "smtpPassword", value = password } },
            }),
            HttpStatusCode.OK);

        Assert.Equal("mail.example.test", first.GetProperty("email").GetProperty("host").GetString());
        Assert.Equal("KALGEE", first.GetProperty("sms").GetProperty("senderId").GetString());
        Assert.Equal("local", first.GetProperty("storageProvider").GetString());
        Assert.Equal(2, first.GetProperty("taxTemplates").GetArrayLength());
        Assert.Equal(120, first.GetProperty("retentionDays").GetInt32());
        Assert.False(first.GetProperty("bankVerificationConfigured").GetBoolean());
        Assert.False(first.TryGetProperty("billing", out _));
        Assert.Equal(new SmtpSettings("mail.example.test", 587, "no-reply@example.test", "mailer", password), await SmtpAsync());

        // Only what is sent changes; the key turns bank verification on.
        var second = await ExpectAsync(
            platform.PutAsJsonAsync(Settings, new { version = 1, retentionDays = 30, secrets = new[] { new { name = "bankVerificationApiKey", value = Random() } } }),
            HttpStatusCode.OK);
        Assert.Equal((2L, 30, true), (second.GetProperty("version").GetInt64(), second.GetProperty("retentionDays").GetInt32(), second.GetProperty("bankVerificationConfigured").GetBoolean()));
        Assert.Equal("dummy-chat", second.GetProperty("whatsapp").GetProperty("provider").GetString());

        // Nothing to save changes no version.
        var same = await ExpectAsync(platform.PutAsJsonAsync(Settings, new { version = 2 }), HttpStatusCode.OK);
        Assert.Equal(2, same.GetProperty("version").GetInt64());
        await ExpectProblemAsync(platform.PutAsJsonAsync(Settings, new { version = 1, retentionDays = 60 }), 409, "conflict-version");
        Assert.DoesNotContain(password, await DatabaseTextAsync(), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Scenario", "BE-T-087")]
    public async Task InvalidSectionsAndSecrets_AreRefused_WithoutRepeatingTheValue()
    {
        var platform = await AsAsync(SuperAdminId);
        var tooLong = new string('k', 501);

        var refused = await ExpectAsync(
            platform.PutAsJsonAsync(Settings, new
            {
                version = 0,
                email = new { host = "bad host", port = 0, from = "nobody" },
                sms = new { provider = new string('p', 51) },
                taxTemplates = new[] { new { name = string.Empty, rate = -1m } },
                retentionDays = 3651,
                secrets = new[] { new { name = "smsApiKey", value = "abc" }, new { name = "smtpPassword", value = tooLong } },
            }),
            HttpStatusCode.BadRequest);

        Assert.Equal(
            ["email.from", "email.host", "email.port", "retentionDays", "secrets[0].value", "secrets[1].value", "sms.provider", "taxTemplates[0].name", "taxTemplates[0].rate"],
            refused.GetProperty("errors").EnumerateObject().Select(e => e.Name).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(tooLong, refused.GetRawText(), StringComparison.Ordinal);
        var value = Random(); // secret-scan:ignore (random)
        await ExpectProblemAsync(
            platform.PutAsJsonAsync(Settings, new { version = 0, secrets = new[] { new { name = "smsApiKey", value }, new { name = "smsApiKey", value } } }),
            400,
            "validation-failed");
        await ExpectProblemAsync((await AsAsync(AshaId)).PutAsJsonAsync(Settings, new { version = 0, retentionDays = 90 }), 403, "forbidden");
        Assert.Equal(0, (await ExpectAsync(platform.GetAsync(Settings), HttpStatusCode.OK)).GetProperty("version").GetInt64());
    }

    [Fact]
    [Trait("Scenario", "BE-T-087")]
    public async Task ParallelSaves_StoreOne_AndRefuseTheOthers()
    {
        var platform = await AsAsync(SuperAdminId);

        foreach (var version in new[] { 0, 1 })
        {
            var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => platform.PutAsJsonAsync(
                Settings, new { version, retentionDays = 40 + i, secrets = new[] { new { name = "smsApiKey", value = Random() } } })));

            Assert.Single(answers, a => a.StatusCode == HttpStatusCode.OK);
            foreach (var refused in answers.Where(a => a.StatusCode != HttpStatusCode.OK))
            {
                await AssertProblemAsync(refused, 409, "conflict-version");
            }
        }
    }

    private static string NewMasterKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static string Random() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));

    private static Task<JsonElement> SaveSecretAsync(HttpClient platform, string name, string value, long version) =>
        ExpectAsync(platform.PutAsJsonAsync(Settings, new { version, secrets = new[] { new { name, value } } }), HttpStatusCode.OK);

    private Task<string?> ReadAsync(string name) => InScopeAsync(services =>
        services.GetRequiredService<ISecretStore>().ReadAsync("platform", name, CancellationToken.None));

    private Task<Domain.Secrets.SecretValue> RowAsync(string name) => InScopeAsync(services =>
        services.GetRequiredService<TestDbContext>().SecretValues.AsNoTracking().SingleAsync(s => s.Name == name));

    private Task<SmtpSettings?> SmtpAsync() => Factory.Services.GetRequiredService<ISavedSmtpSettings>().FindAsync(CancellationToken.None);

    /// <summary>Every row of every table as the owner reads it.</summary>
    private async Task<string> DatabaseTextAsync()
    {
        await using var connection = new NpgsqlConnection(PostgresFixture.AsOwner(Factory.ConnectionString));
        await connection.OpenAsync();
        var tables = new List<string>();
        await using (var list = new NpgsqlCommand("select tablename from pg_tables where schemaname = 'public'", connection))
        await using (var reader = await list.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                tables.Add(reader.GetString(0));
            }
        }

        var text = new StringBuilder();
        foreach (var table in tables)
        {
            await using var rows = new NpgsqlCommand($"select coalesce(string_agg(t::text, chr(10)), '') from \"{table}\" t", connection);
            text.AppendLine((string)(await rows.ExecuteScalarAsync())!);
        }

        return text.ToString();
    }
}

/// <summary>The API started without a master key (TS-011 step 1).</summary>
[Trait("Batch", "WB-1.2.3")]
public sealed class SecretStoreWithoutKeyTests : CompanyTestBase
{
    public SecretStoreWithoutKeyTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-087")]
    public async Task SecretsAreRefused_AndNothingOfTheRequestIsSaved_WhileTheRestWorks()
    {
        var platform = await AsAsync(SuperAdminId);

        await ExpectProblemAsync(
            platform.PutAsJsonAsync("/v1/platform/settings", new { version = 0, retentionDays = 90, secrets = new[] { new { name = "smsApiKey", value = "dummy-value" } } }),
            422,
            "secret-store-not-configured");
        var saved = await ExpectAsync(platform.PutAsJsonAsync("/v1/platform/settings", new { version = 0, retentionDays = 45 }), HttpStatusCode.OK);

        Assert.Equal((1L, 45), (saved.GetProperty("version").GetInt64(), saved.GetProperty("retentionDays").GetInt32()));
        Assert.All(saved.GetProperty("secrets").EnumerateArray(), s => Assert.False(s.GetProperty("configured").GetBoolean()));
    }
}
