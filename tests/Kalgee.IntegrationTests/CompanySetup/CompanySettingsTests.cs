using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;

using Kalgee.Application.Secrets;
using Kalgee.Domain.Users;
using Kalgee.IntegrationTests.Companies;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.Extensions.DependencyInjection;

using Npgsql;

namespace Kalgee.IntegrationTests.CompanySetup;

/// <summary>The company profile and settings as the Company Admin uses them (TS-012 steps 1 to 5). Every key is random test data.</summary>
[Trait("Batch", "WB-1.3.1")]
public sealed class CompanySettingsTests : CompanyTestBase
{
    private const string Profile = "/v1/company/profile";
    private const string Settings = "/v1/company/settings";
    private const string AccountNumber = "000123456789";

    private readonly string _masterKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    public CompanySettingsTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected override void Configure(ApiFactory factory)
    {
        base.Configure(factory);
        factory.Settings["Secrets:MasterKey"] = _masterKey;
    }

    [Fact]
    [Trait("Scenario", "BE-T-091")]
    public async Task Profile_IgnoresGstinAndPan_StockRulesStayFixed_AndAStaleVersionIsRefused()
    {
        var admin = await AsAsync(AshaId);
        var before = await ExpectAsync(admin.GetAsync(Profile), HttpStatusCode.OK);
        var version = before.GetProperty("version").GetInt64();

        var saved = await ExpectAsync(
            admin.PatchAsJsonAsync(Profile, new { version, name = "Alpha Sweets", gstin = "changed", pan = "changed", currency = "USD", stockRules = new { fefo = false } }),
            HttpStatusCode.OK);

        Assert.Equal("Alpha Sweets", saved.GetProperty("name").GetString());
        foreach (var field in new[] { "gstin", "pan", "currency", "stateCode", "contactEmail" })
        {
            Assert.Equal(before.GetProperty(field).GetString(), saved.GetProperty(field).GetString());
        }

        await ExpectProblemAsync(admin.PatchAsJsonAsync(Profile, new { version, name = "Late edit" }), 409, "conflict-version");

        await ExpectAsync(admin.PatchAsJsonAsync(Settings, new { version = 0, stockRules = new { fefo = false, negativeStockAllowed = true } }), HttpStatusCode.OK);
        var rules = (await ExpectAsync(admin.GetAsync(Settings), HttpStatusCode.OK)).GetProperty("stockRules");
        Assert.Equal((true, false), (rules.GetProperty("fefo").GetBoolean(), rules.GetProperty("negativeStockAllowed").GetBoolean()));

        // Every permission does not make a staff member the Company Admin.
        var staff = await AsAsync(await AddStaffAsync(CompanyA, "All Rights", await AddRoleAsync(CompanyA, "Everything", "staff:view", "roles:edit")));
        await ExpectProblemAsync(staff.GetAsync(Profile), 403, "forbidden");
        await ExpectProblemAsync(staff.GetAsync(Settings), 403, "forbidden");
        await ExpectProblemAsync(staff.PatchAsJsonAsync(Settings, new { version = 0 }), 403, "forbidden");
    }

    [Fact]
    [Trait("Scenario", "BE-T-091")]
    public async Task Logo_IsUploadedByTheCompanyAdmin_UsedInTheProfile_AndSeenByTheSuperAdmin()
    {
        var platform = await AsAsync(SuperAdminId);
        var admin = await AsAsync(AshaId);
        using var form = Upload(Png(512), "logo.png", "company-logo");
        var logo = (await ExpectAsync(admin.PostAsync("/v1/files", form), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        var photo = await UploadAsync(admin);
        var other = await AsAsync(ChitraId);
        using var otherForm = Upload(Png(512), "other.png", "company-logo");
        var otherLogo = (await ExpectAsync(other.PostAsync("/v1/files", otherForm), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        var version = (await ExpectAsync(admin.GetAsync(Profile), HttpStatusCode.OK)).GetProperty("version").GetInt64();

        foreach (var refused in new[] { photo, otherLogo, Guid.NewGuid() })
        {
            await ExpectProblemAsync(admin.PatchAsJsonAsync(Profile, new { version, logoFileId = refused }), 400, "validation-failed");
        }

        var saved = await ExpectAsync(admin.PatchAsJsonAsync(Profile, new { version, logoFileId = logo }), HttpStatusCode.OK);
        Assert.Equal(logo, saved.GetProperty("logoFileId").GetGuid());
        Assert.Equal(HttpStatusCode.OK, (await platform.GetAsync($"/v1/files/{logo}")).StatusCode);
        // The Super Admin reads company logos, not the other files of a company; another company reads neither.
        Assert.Equal(HttpStatusCode.NotFound, (await platform.GetAsync($"/v1/files/{photo}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/v1/files/{logo}")).StatusCode);

        var removed = await ExpectAsync(
            admin.PatchAsJsonAsync(Profile, new { version = saved.GetProperty("version").GetInt64(), logoFileId = (Guid?)null }), HttpStatusCode.OK);
        Assert.Equal(JsonValueKind.Null, removed.GetProperty("logoFileId").ValueKind);

        var staff = await AsAsync(await AddStaffAsync(CompanyA, "No Logo", await AddRoleAsync(CompanyA, "Viewers", "staff:view")));
        using var staffForm = Upload(Png(512), "logo.png", "company-logo");
        await ExpectProblemAsync(staff.PostAsync("/v1/files", staffForm), 403, "forbidden");
    }

    [Fact]
    [Trait("Scenario", "BE-T-135")]
    public async Task Settings_StartWithTheDefaults_AreSavedAndAudited_AndTheIdleOverrideEndsTheSession()
    {
        var admin = await AsAsync(AshaId);

        var defaults = await ExpectAsync(admin.GetAsync(Settings), HttpStatusCode.OK);

        Assert.Equal(0, defaults.GetProperty("version").GetInt64());
        Assert.Equal("standard", defaults.GetProperty("invoiceTemplate").GetString());
        Assert.Equal("INV", defaults.GetProperty("invoicePrefix").GetString());
        Assert.Equal("INV/2627/00001", defaults.GetProperty("invoiceNumberExample").GetString());
        Assert.Equal([30, 15, 7], Days(defaults));
        Assert.Equal(5000m, defaults.GetProperty("approvalValue").GetDecimal());
        Assert.Equal(JsonValueKind.Null, defaults.GetProperty("idleTimeoutMinutes").ValueKind);
        Assert.Equal(30, defaults.GetProperty("effectiveIdleTimeoutMinutes").GetInt32());
        Assert.Equal("average", defaults.GetProperty("rmcPriceBasis").GetString());
        Assert.False(defaults.GetProperty("bank").GetProperty("accountNumber").GetProperty("configured").GetBoolean());

        await ExpectProblemAsync(
            admin.PatchAsJsonAsync(Settings, new { version = 0, invoicePrefix = "toolong", expiryAlertDays = new[] { 7, 7 }, idleTimeoutMinutes = 4 }),
            400,
            "validation-failed");
        var saved = await ExpectAsync(
            admin.PatchAsJsonAsync(Settings, new
            {
                version = 0,
                fssaiLicenceNumber = "12345678901234",
                bankName = "Sample Bank",
                ifsc = "ABCD0123456",
                invoiceTemplate = "thermal",
                invoicePrefix = "AL01",
                expiryAlertDays = new[] { 5, 60, 20 },
                approvalValue = 0,
                idleTimeoutMinutes = 10,
                rmcPriceBasis = "batch_actual",
            }),
            HttpStatusCode.OK);

        Assert.Equal([60, 20, 5], Days(saved));
        Assert.Equal(0m, saved.GetProperty("approvalValue").GetDecimal());
        Assert.Equal("batch_actual", saved.GetProperty("rmcPriceBasis").GetString());
        Assert.Equal("AL01/2627/00001", saved.GetProperty("invoiceNumberExample").GetString());
        Assert.Equal(10, saved.GetProperty("effectiveIdleTimeoutMinutes").GetInt32());
        await ExpectProblemAsync(admin.PatchAsJsonAsync(Settings, new { version = 0, invoicePrefix = "NEW" }), 409, "conflict-version");
        // Only what is sent changes; a text sent as null is cleared.
        var cleared = await ExpectAsync(
            admin.PatchAsJsonAsync(Settings, new { version = saved.GetProperty("version").GetInt64(), bankName = (string?)null }), HttpStatusCode.OK);
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("bank").GetProperty("bankName").ValueKind);
        Assert.Equal("ABCD0123456", cleared.GetProperty("bank").GetProperty("ifsc").GetString());
        Assert.Equal(10, cleared.GetProperty("idleTimeoutMinutes").GetInt32());
        Assert.Contains(await AuditRowsAsync(), a => a.EntityType == "companySettings" && a.CompanyId == CompanyA && a.Action == "create");
        Assert.Contains(await AuditRowsAsync(), a => a.EntityType == "companySettings" && a.CompanyId == CompanyA && a.Action == "update");

        using var login = await LoginResponseAsync(EmailA, Phrase, mobile: true, "Phone", null);
        Assert.Equal(10, (await ReadJsonAsync(login)).GetProperty("idleTimeoutMinutes").GetInt32());
        var signedIn = await ReadSignedInAsync(login);
        var other = await SignInAsync("chitra.admin@example.test", mobile: true);
        Factory.Clock.UtcNow += TimeSpan.FromMinutes(11);

        using var call = await SendAsAsync(await WithFreshAccessTokenAsync(signedIn, AshaId), HttpMethod.Get, Settings);
        using var refresh = await RefreshAsync(signedIn);
        // The other company keeps the platform's timeout.
        using var elsewhere = await SendAsAsync(await WithFreshAccessTokenAsync(other, ChitraId), HttpMethod.Get, Settings);

        await AssertProblemAsync(call, 401, "session-expired");
        await AssertProblemAsync(refresh, 401, "session-expired");
        Assert.Equal(UserSession.ReasonIdleTimeout, (await SessionRowAsync(signedIn.SessionId)).RevokeReason);
        Assert.Equal(HttpStatusCode.OK, elsewhere.StatusCode);
    }

    [Fact]
    [Trait("Scenario", "BE-T-136")]
    public async Task BankAccountNumber_IsStoredEncrypted_ShownByItsLastCharacters_AndKeptWhenNotSent()
    {
        var admin = await AsAsync(AshaId);

        var saved = await ExpectAsync(admin.PatchAsJsonAsync(Settings, new { version = 0, bankAccountNumber = AccountNumber }), HttpStatusCode.OK);
        var read = await ExpectAsync(admin.GetAsync(Settings), HttpStatusCode.OK);

        foreach (var answer in new[] { saved, read })
        {
            Assert.DoesNotContain(AccountNumber, answer.GetRawText(), StringComparison.Ordinal);
            var mask = answer.GetProperty("bank").GetProperty("accountNumber");
            Assert.Equal((true, AccountNumber[^4..]), (mask.GetProperty("configured").GetBoolean(), mask.GetProperty("last4").GetString()));
        }

        var scope = SecretScopes.Company(CompanyA);
        Assert.Equal($"company:{CompanyA:N}", scope);
        var stored = await ScalarAsync($"select encode(ciphertext, 'hex') || ':' || t::text from secret_values t where scope = '{scope}' and name = 'bank.accountNumber'");
        Assert.DoesNotContain(AccountNumber, stored, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToHexStringLower(System.Text.Encoding.UTF8.GetBytes(AccountNumber)), stored, StringComparison.Ordinal);

        await ExpectAsync(
            admin.PatchAsJsonAsync(Settings, new { version = read.GetProperty("version").GetInt64(), accountHolder = "Alpha Foods" }), HttpStatusCode.OK);
        Assert.Equal(AccountNumber, await InScopeAsync(services => services.GetRequiredService<ISecretStore>().ReadAsync(scope, "bank.accountNumber", CancellationToken.None)));

        var audit = await AuditRowsAsync();
        Assert.Single(audit, a => a.Action == "secret-saved" && a.CompanyId == CompanyA && a.ActorUserId == AshaId);
        // The row of the stored value belongs to the company's trail, so its export and purge include it.
        Assert.Equal(CompanyA, Assert.Single(audit, a => a.EntityType == "secretValue").CompanyId);
        Assert.All(audit, a => Assert.DoesNotContain(AccountNumber, a.Changes ?? string.Empty, StringComparison.Ordinal));
        Assert.All(Factory.Logs.Entries, entry => Assert.DoesNotContain(AccountNumber, entry, StringComparison.Ordinal));
        // The Super Admin logged in as the company may replace it, and the event is his (SEC-BE-017).
        var (actingAs, _) = await LoginAsAsync(await AsAsync(SuperAdminId), CompanyA);
        var current = await ExpectAsync(actingAs.GetAsync(Settings), HttpStatusCode.OK);
        await ExpectAsync(
            actingAs.PatchAsJsonAsync(Settings, new { version = current.GetProperty("version").GetInt64(), bankAccountNumber = "999988887777" }), HttpStatusCode.OK);
        Assert.Single(await AuditRowsAsync(), a => a.Action == "secret-saved" && a.ActorUserId == SuperAdminId && a.ViaImpersonation && a.CompanyId == CompanyA);
        // The other company has no number.
        var other = await ExpectAsync((await AsAsync(ChitraId)).GetAsync(Settings), HttpStatusCode.OK);
        Assert.False(other.GetProperty("bank").GetProperty("accountNumber").GetProperty("configured").GetBoolean());
    }

    private static int[] Days(JsonElement settings) => [.. settings.GetProperty("expiryAlertDays").EnumerateArray().Select(d => d.GetInt32())];

    private async Task<string> ScalarAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(Factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (string)(await command.ExecuteScalarAsync())!;
    }
}
