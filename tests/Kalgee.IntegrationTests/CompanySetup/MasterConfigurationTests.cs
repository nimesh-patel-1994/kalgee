using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;

using Kalgee.Application.Common;
using Kalgee.Application.CompanySetup;
using Kalgee.Application.Secrets;
using Kalgee.Domain.Access;
using Kalgee.Domain.CompanySetup;
using Kalgee.IntegrationTests.Subscriptions;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.Extensions.DependencyInjection;

using Npgsql;

namespace Kalgee.IntegrationTests.CompanySetup;

/// <summary>The Master Configuration as the Company Admin uses it (TS-012 steps 6 to 9). Every key is dummy test data.</summary>
[Trait("Batch", "WB-1.3.1")]
public sealed class MasterConfigurationTests : SubscriptionTestBase
{
    private const string Configuration = "/v1/company/master-configuration";
    private const string ApiKey = "dummy-whatsapp-key-4821"; // secret-scan:ignore (dummy)

    private static readonly object WhatsAppFields = new { provider = "Sample Provider", senderId = "100200" };

    private readonly string _masterKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public MasterConfigurationTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected override void Configure(ApiFactory factory)
    {
        base.Configure(factory);
        factory.Settings["Secrets:MasterKey"] = _masterKey;
    }

    [Fact]
    [Trait("Scenario", "BE-T-092")]
    public async Task WhatsAppWithoutKeysStaysInactive_SavedKeysShowOnlyTheirLastCharacters_AndStaffAreRefused()
    {
        var admin = await AsAsync(AshaId);
        var start = await ExpectAsync(admin.GetAsync(Configuration), HttpStatusCode.OK);
        Assert.Equal(
            FeatureCatalogue.All.Select(f => MasterConfigurationEntry.CodeOf(f.Code)),
            start.GetProperty("features").EnumerateArray().Select(f => Text(f, "code")));
        Assert.True(start.GetProperty("secretStoreConfigured").GetBoolean());
        Assert.Equal(("not-set", false), (Text(Feature(start, "default_tax"), "inactiveReason"), Feature(start, "default_tax").GetProperty("editable").GetBoolean()));

        var on = await ExpectAsync(SaveAsync(admin, "whatsapp", new { enabled = true, settings = WhatsAppFields, version = 0 }), HttpStatusCode.OK);

        Assert.Equal((true, false, "keys-needed"), (on.GetProperty("enabled").GetBoolean(), on.GetProperty("active").GetBoolean(), Text(on, "inactiveReason")));
        Assert.Equal("apiKey", Assert.Single(on.GetProperty("missing").EnumerateArray()).GetString());

        var saved = await ExpectAsync(
            SaveAsync(admin, "whatsapp", new { enabled = true, secrets = Keys(("apiKey", ApiKey)), version = Version(on) }), HttpStatusCode.OK);
        var reloaded = await ExpectAsync(admin.GetAsync(Configuration), HttpStatusCode.OK);

        Assert.True(saved.GetProperty("active").GetBoolean());
        Assert.NotEqual(Version(on), Version(saved));
        Assert.DoesNotContain(ApiKey, reloaded.GetRawText(), StringComparison.Ordinal);
        var whatsapp = Feature(reloaded, "whatsapp");
        var key = Assert.Single(whatsapp.GetProperty("secrets").EnumerateArray());
        Assert.Equal((true, true, ApiKey[^4..]), (key.GetProperty("configured").GetBoolean(), key.GetProperty("required").GetBoolean(), Text(key, "last4")));
        // Left out, the settings and the key stay.
        Assert.Equal("100200", Text(whatsapp.GetProperty("settings"), "senderId"));
        var off = await ExpectAsync(SaveAsync(admin, "whatsapp", new { enabled = false, version = Version(saved) }), HttpStatusCode.OK);
        Assert.Equal("switched-off", Text(off, "inactiveReason"));
        Assert.True(Assert.Single(off.GetProperty("secrets").EnumerateArray()).GetProperty("configured").GetBoolean());
        await ExpectProblemAsync(SaveAsync(admin, "whatsapp", new { enabled = true, version = Version(saved) }), 409, "conflict-version");

        var grants = ModuleCatalogue.Everything.Grants.Select(g => g.ToString()).ToArray();
        var staff = await AsAsync(await AddStaffAsync(CompanyA, "All Rights", await AddRoleAsync(CompanyA, "Everything", grants)));
        await ExpectProblemAsync(staff.GetAsync(Configuration), 403, "forbidden");
        await ExpectProblemAsync(SaveAsync(staff, "payroll", new { enabled = true, version = 0 }), 403, "forbidden");
    }

    [Fact]
    [Trait("Scenario", "BE-T-138")]
    public async Task KeysStayWithTheirCompany_EveryUseAndChangeIsRecorded_AndNeverWithTheValue()
    {
        var admin = await AsAsync(AshaId);
        await ExpectAsync(
            SaveAsync(admin, "whatsapp", new { enabled = true, settings = WhatsAppFields, secrets = Keys(("apiKey", ApiKey)), version = 0 }), HttpStatusCode.OK);

        var other = await ExpectAsync((await AsAsync(ChitraId)).GetAsync(Configuration), HttpStatusCode.OK);
        var theirs = await ReadKeysAsync(CompanyB);
        var mine = await ReadKeysAsync(CompanyA);

        Assert.Equal("switched-off", Text(Feature(other, "whatsapp"), "inactiveReason"));
        Assert.False(Assert.Single(Feature(other, "whatsapp").GetProperty("secrets").EnumerateArray()).GetProperty("configured").GetBoolean());
        Assert.False(theirs.State.Active);
        Assert.Empty(theirs.Values);
        Assert.Equal(ApiKey, mine.Values[FeatureSecretName.ApiKey]);
        var audit = await AuditRowsAsync();
        var used = Assert.Single(audit, a => a.Action == "secret-used");
        Assert.Equal(CompanyA, used.CompanyId);
        Assert.Contains("whatsapp.apiKey", used.Changes, StringComparison.Ordinal);
        Assert.Single(audit, a => a.Action == "secret-saved" && a.CompanyId == CompanyA && a.ActorUserId == AshaId && !a.ViaImpersonation);

        var (actingAs, _) = await LoginAsAsync(await AsAsync(SuperAdminId), CompanyA);
        var current = Feature(await ExpectAsync(actingAs.GetAsync(Configuration), HttpStatusCode.OK), "whatsapp");
        const string Replacement = "dummy-replaced-key-7755"; // secret-scan:ignore (dummy)
        await ExpectAsync(
            SaveAsync(actingAs, "whatsapp", new { enabled = true, secrets = Keys(("apiKey", Replacement)), version = Version(current) }), HttpStatusCode.OK);
        Assert.Equal(Replacement, (await ReadKeysAsync(CompanyA)).Values[FeatureSecretName.ApiKey]);
        audit = await AuditRowsAsync();
        Assert.Single(audit, a => a.Action == "secret-saved" && a.ActorUserId == SuperAdminId && a.ViaImpersonation && a.CompanyId == CompanyA);
        foreach (var value in new[] { ApiKey, Replacement })
        {
            Assert.All(audit, a => Assert.DoesNotContain(value, a.Changes ?? string.Empty, StringComparison.Ordinal));
            Assert.All(Factory.Logs.Entries, entry => Assert.DoesNotContain(value, entry, StringComparison.Ordinal));
        }

        // A value that no longer decrypts (as after a change of the master key) makes the feature need its key again.
        await ExecuteAsync($"update secret_values set tag = decode(repeat('00', 16), 'hex') where scope = '{SecretScopes.Company(CompanyA)}'");
        var unreadable = await ReadKeysAsync(CompanyA);
        Assert.Equal((false, FeatureInactiveReason.KeysNeeded), (unreadable.State.Active, unreadable.State.Reason));
        Assert.Empty(unreadable.Values);
    }

    [Fact]
    [Trait("Scenario", "BE-T-138")]
    public async Task ARefusedSave_StoresNothing()
    {
        var admin = await AsAsync(AshaId);

        var badFormat = await ExpectAsync(
            SaveAsync(admin, "store_razorpay", new { enabled = true, secrets = Keys(("keyId", "sample-key-id"), ("keySecret", "sample-value")), version = 0 }),
            HttpStatusCode.BadRequest);
        Assert.True(badFormat.GetProperty("errors").TryGetProperty("secrets[0].value", out _));
        Assert.DoesNotContain("sample-key-id", badFormat.GetRawText(), StringComparison.Ordinal);
        await ExpectProblemAsync(SaveAsync(admin, "whatsapp", new { enabled = true, secrets = Keys(("password", "sample-value")), version = 0 }), 400, "validation-failed");
        var notTaken = await ExpectAsync(
            SaveAsync(admin, "whatsapp", new { enabled = true, settings = new { domain = "shop.example.com" }, version = 0 }), HttpStatusCode.BadRequest);
        Assert.True(notTaken.GetProperty("errors").TryGetProperty("settings.domain", out _));
        await ExpectProblemAsync(
            SaveAsync(admin, "custom_domain", new { enabled = true, settings = new { domain = "https://shop.example.com/x" }, version = 0 }), 400, "validation-failed");
        await ExpectProblemAsync(
            SaveAsync(admin, "ca_monthly_pack", new { enabled = true, settings = new { caEmails = new[] { new { address = "ca@example.test", cc = true } } }, version = 0 }),
            400,
            "validation-failed");
        await ExpectProblemAsync(SaveAsync(admin, "default_tax", new { enabled = true, version = 0 }), 422, "feature-managed-elsewhere");
        await ExpectProblemAsync(SaveAsync(admin, "unknown", new { enabled = true, version = 0 }), 400, "validation-failed");
        await ExpectProblemAsync(SaveAsync(admin, "payroll", new { enabled = true, version = 3 }), 409, "conflict-version");

        Assert.Equal("0", await ScalarAsync($"select ((select count(*) from master_configuration) + (select count(*) from secret_values where scope = '{SecretScopes.Company(CompanyA)}'))::text"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-092")]
    public async Task StoreFeatures_NeedECommerceInThePlan_AndTheCaPackItsFields()
    {
        var platform = await AsAsync(SuperAdminId);
        var shop = new { name = "Shop", planType = "inventory_ecommerce", cycles = new[] { Cycle(ecommerce: true) } };
        var shopPlan = (await ExpectAsync(platform.PostAsJsonAsync(Plans, shop), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        await ApplyAsync(platform, CompanyA, "assign", shopPlan);
        var admin = await AsAsync(AshaId);
        var cod = await ExpectAsync(SaveAsync(admin, "cod", new { enabled = true, version = 0 }), HttpStatusCode.OK);
        Assert.True(cod.GetProperty("active").GetBoolean());

        await ApplyAsync(platform, CompanyA, "downgrade", await CreatePlanAsync(platform, "Stock only", Cycle()));

        var after = await ExpectAsync(admin.GetAsync(Configuration), HttpStatusCode.OK);
        Assert.False(after.GetProperty("ecommerceInPlan").GetBoolean());
        Assert.Equal("not-in-plan", Text(Feature(after, "cod"), "inactiveReason"));
        await ExpectProblemAsync(SaveAsync(admin, "ecommerce_settings", new { enabled = true, version = 0 }), 422, "ecommerce-not-in-plan");
        // Switching off is always allowed.
        await ExpectAsync(SaveAsync(admin, "cod", new { enabled = false, version = Version(Feature(after, "cod")) }), HttpStatusCode.OK);

        var pack = await ExpectAsync(SaveAsync(admin, "ca_monthly_pack", new { enabled = true, version = 0 }), HttpStatusCode.OK);
        Assert.Equal("fields-needed", Text(pack, "inactiveReason"));
        var filled = new { caName = "Dev Accountant", firmName = "Sample Associates", caMobile = "+919822222222", caEmails = new[] { new { address = "ca@example.test" } } };
        var active = await ExpectAsync(
            SaveAsync(admin, "ca_monthly_pack", new { enabled = true, settings = filled, version = Version(pack) }), HttpStatusCode.OK);
        Assert.True(active.GetProperty("active").GetBoolean());
        Assert.Equal("ca@example.test", Text(Assert.Single(active.GetProperty("settings").GetProperty("caEmails").EnumerateArray()), "address"));
    }

    private static Task<HttpResponseMessage> SaveAsync(HttpClient client, string feature, object body) =>
        client.PutAsJsonAsync($"{Configuration}/{feature}", body);

    private static object[] Keys(params (string Name, string Value)[] keys) => [.. keys.Select(k => new { name = k.Name, value = k.Value })];

    private static JsonElement Feature(JsonElement configuration, string code) =>
        configuration.GetProperty("features").EnumerateArray().Single(f => Text(f, "code") == code);

    private static long Version(JsonElement feature) => feature.GetProperty("version").GetInt64();

    /// <summary>What a later phase gets from the gate while working for the company.</summary>
    private Task<FeatureKeys> ReadKeysAsync(Guid companyId) => InScopeAsync(services =>
    {
        services.GetRequiredService<RequestContext>().CompanyId = companyId;
        return services.GetRequiredService<IFeatureGate>().ReadKeysAsync(FeatureCode.Whatsapp, CancellationToken.None);
    });

    private async Task<string> ScalarAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(Factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (string)(await command.ExecuteScalarAsync())!;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(Factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        Assert.True(await command.ExecuteNonQueryAsync() > 0);
    }
}

/// <summary>Without a platform master key no company key can be saved; the switches still work (TS-012 step 8).</summary>
[Trait("Batch", "WB-1.3.1")]
[Trait("Scenario", "BE-T-138")]
public sealed class MasterConfigurationWithoutSecretStoreTests : SubscriptionTestBase
{
    private const string Configuration = "/v1/company/master-configuration";

    public MasterConfigurationWithoutSecretStoreTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected override void Configure(ApiFactory factory)
    {
        base.Configure(factory);
        factory.Settings["Secrets:MasterKey"] = string.Empty;
    }

    [Fact]
    public async Task SavingAKey_IsRefused()
    {
        var admin = await AsAsync(AshaId);
        var secrets = new[] { new { name = "apiKey", value = "dummy-value-123" } }; // secret-scan:ignore (dummy)

        await ExpectProblemAsync(admin.PutAsJsonAsync($"{Configuration}/sms", new { enabled = true, secrets, version = 0 }), 422, "secret-store-not-configured");

        var configuration = await ExpectAsync(admin.GetAsync(Configuration), HttpStatusCode.OK);
        Assert.False(configuration.GetProperty("secretStoreConfigured").GetBoolean());
        await ExpectAsync(admin.PutAsJsonAsync($"{Configuration}/payroll", new { enabled = true, version = 0 }), HttpStatusCode.OK);
    }
}
