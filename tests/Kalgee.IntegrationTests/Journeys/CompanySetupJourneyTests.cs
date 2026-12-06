using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Kalgee.IntegrationTests.Importing;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Journeys;

/// <summary>
/// MS-1.3 integration (TS-020, WB-1.3.4 detail): a company set up from zero, over HTTP only, with the fake clock, the inline import
/// queue and the import files of the demo (<c>docs/demo/data/MS-1.3</c>). Every name, number and key is made up.
/// </summary>
[Trait("Batch", "WB-1.3.4")]
public sealed class CompanySetupJourneyTests : ImportTestBase
{
    private const string SuperAdminEmail = "sam.super@example.test";
    private const string AdminEmail = "lotus.admin@example.test";
    private const string StaffEmail = "lotus.staff@example.test";
    private const string AccountNumber = "000555566667";
    private const string Settings = "/v1/company/settings";
    private const string Configuration = "/v1/company/master-configuration";
    private const string TaxDefaults = "/v1/company/tax-defaults";

    private readonly string _masterKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    private readonly string _whatsAppKey = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    public CompanySetupJourneyTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected override void Configure(ApiFactory factory)
    {
        base.Configure(factory);
        factory.Settings["Secrets:MasterKey"] = _masterKey;
    }

    [Fact]
    [Trait("Scenario", "BE-T-104")]
    public async Task Journey_ACompanyIsSetUpFromZero_WithItsSettingsMastersImportsAndTax()
    {
        // The Super Admin creates the company, its Company Admin and a plan with five staff.
        var platform = await SignedInAsync(SuperAdminEmail);
        var companyId = IdOf(await CreateCompanyAsync(platform, "Lotus Kitchen Supplies", "DDDDD3333D"));
        await ExpectAsync(CreateAdminAsync(platform, companyId, AdminEmail), HttpStatusCode.Created);
        var planId = IdOf(await ExpectAsync(
            platform.PostAsJsonAsync("/v1/platform/plans", new
            {
                name = "Setup five",
                planType = "inventory",
                cycles = new[]
                {
                    new
                    {
                        cycle = "monthly", price = 999, trialDays = 0, graceDays = 3, maxStaff = 5, maxProducts = 100, ecommerce = false,
                        modules = new[] { "categories", "brands", "units", "suppliers", "tax" },
                    },
                },
            }),
            HttpStatusCode.Created));
        var assigned = (await ExpectAsync(
                platform.PostAsJsonAsync($"{Platform}/{companyId}/subscription/actions", new { action = "assign", reason = "First plan", planId, cycle = "monthly" }),
                HttpStatusCode.OK))
            .GetProperty("subscription");
        var food = IdOf(await CreateAsync(platform, "/v1/platform/global-categories", new { name = "Food", profileCode = "food" }));

        // The Company Admin sets the password from the invitation and signs in.
        await SetPasswordByLinkAsync(AdminEmail, Phrase);
        var admin = await SignedInAsync(AdminEmail);

        await SaveProfileAndSettingsAsync(admin);
        await SaveBankAccountAsync(admin);
        await SwitchWhatsAppOnAsync(admin);

        // The subscription page: the plan, no staff of five yet, and when it renews.
        var mine = await ExpectAsync(admin.GetAsync("/v1/company/subscription"), HttpStatusCode.OK);
        Assert.Equal("Setup five", Str(mine.GetProperty("subscription"), "planName"));
        Assert.Equal((0, 5), StaffMeter(mine));
        var end = DateOnly.Parse(Str(assigned, "endDate")!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(end.AddDays(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), Str(mine, "renewalDate"));

        // Company state 24, buyer state 27: inter-state, IGST.
        var supply = await ExpectAsync(
            admin.PostAsJsonAsync("/v1/tax/place-of-supply", new { buyerStateCode = "27", amount = 100, ratePercent = 12 }), HttpStatusCode.OK);
        Assert.Equal(("24", "27", "inter-state"), (Str(supply, "sellerStateCode"), Str(supply, "placeOfSupply"), Str(supply, "supplyType")));
        var component = Assert.Single(supply.GetProperty("components").EnumerateArray());
        Assert.Equal(("IGST", 12m), (Str(component, "code"), component.GetProperty("amount").GetDecimal()));

        await ImportUnitsAsync(admin);
        await SetUpCategoriesAsync(admin, food);
        await ImportDemoFileAsync(admin, "brands", 4);
        Assert.Equal(4, (await ItemsAsync(admin, "/v1/brands?pageSize=100")).Count);
        await ImportDemoFileAsync(admin, "suppliers", 6);
        await ExportSuppliersAsync(admin);
        await ChangeTheDefaultTaxAsync(admin);

        // A staff user of the company is refused the Master Configuration, whatever the role allows.
        var roleId = IdOf(await ExpectAsync(
            admin.PostAsJsonAsync("/v1/roles", new { name = "Catalogue viewer", permissions = Permissions("categories:view") }), HttpStatusCode.Created));
        await ExpectAsync(CreateStaffAsync(admin, StaffEmail, roleId), HttpStatusCode.Created);
        await SetPasswordByLinkAsync(StaffEmail, Phrase);
        var staff = await SignedInAsync(StaffEmail);
        await ExpectAsync(staff.GetAsync("/v1/categories"), HttpStatusCode.OK);
        await ExpectProblemAsync(staff.GetAsync(Configuration), 403, "forbidden");
        Assert.Equal((1, 5), StaffMeter(await ExpectAsync(admin.GetAsync("/v1/company/subscription"), HttpStatusCode.OK)));
    }

    private static async Task SaveProfileAndSettingsAsync(HttpClient admin)
    {
        var profile = await ExpectAsync(admin.GetAsync("/v1/company/profile"), HttpStatusCode.OK);
        Assert.Equal("24", Str(profile, "stateCode"));
        await ExpectAsync(
            admin.PatchAsJsonAsync("/v1/company/profile", new
            {
                version = VersionOf(profile),
                address = new { line1 = "7 Sample Bazaar", line2 = "Near Test Tower", city = "Ahmedabad", pincode = "380009" },
            }),
            HttpStatusCode.OK);
        var saved = await ExpectAsync(admin.GetAsync("/v1/company/profile"), HttpStatusCode.OK);
        Assert.Equal("7 Sample Bazaar", Str(saved.GetProperty("address"), "line1"));

        await ExpectAsync(
            admin.PatchAsJsonAsync(Settings, new
            {
                version = 0,
                invoicePrefix = "LKS",
                expiryAlertDays = new[] { 60, 30, 7 },
                approvalValue = 7500,
                rmcPriceBasis = "latest",
            }),
            HttpStatusCode.OK);
        var settings = await ExpectAsync(admin.GetAsync(Settings), HttpStatusCode.OK);
        Assert.Equal(("LKS", "LKS/2627/00001", "latest"), (Str(settings, "invoicePrefix"), Str(settings, "invoiceNumberExample"), Str(settings, "rmcPriceBasis")));
        Assert.Equal([60, 30, 7], settings.GetProperty("expiryAlertDays").EnumerateArray().Select(d => d.GetInt32()));
        Assert.Equal(7500m, settings.GetProperty("approvalValue").GetDecimal());
        var rules = settings.GetProperty("stockRules");
        Assert.Equal((true, false), (rules.GetProperty("fefo").GetBoolean(), rules.GetProperty("negativeStockAllowed").GetBoolean()));
    }

    private static async Task SaveBankAccountAsync(HttpClient admin)
    {
        var version = VersionOf(await ExpectAsync(admin.GetAsync(Settings), HttpStatusCode.OK));
        var saved = await ExpectAsync(
            admin.PatchAsJsonAsync(Settings, new
            {
                version,
                bankName = "Sample Bank",
                branch = "Test Branch",
                ifsc = "ABCD0123456",
                accountHolder = "Lotus Kitchen Supplies",
                bankAccountNumber = AccountNumber,
            }),
            HttpStatusCode.OK);

        var reloaded = await ExpectAsync(admin.GetAsync(Settings), HttpStatusCode.OK);

        Assert.DoesNotContain(AccountNumber, saved.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain(AccountNumber, reloaded.GetRawText(), StringComparison.Ordinal);
        var number = reloaded.GetProperty("bank").GetProperty("accountNumber");
        Assert.Equal((true, AccountNumber[^4..]), (number.GetProperty("configured").GetBoolean(), Str(number, "last4")));
    }

    private async Task SwitchWhatsAppOnAsync(HttpClient admin)
    {
        var url = $"{Configuration}/whatsapp";
        var saved = await ExpectAsync(
            admin.PutAsJsonAsync(url, new { enabled = false, settings = new { provider = "Sample Provider", senderId = "100200" }, version = 0 }),
            HttpStatusCode.OK);
        Assert.Equal((false, false, "switched-off"), (saved.GetProperty("enabled").GetBoolean(), saved.GetProperty("active").GetBoolean(), Str(saved, "inactiveReason")));
        var on = await ExpectAsync(admin.PutAsJsonAsync(url, new { enabled = true, version = VersionOf(saved) }), HttpStatusCode.OK);
        Assert.Equal((true, false, "keys-needed"), (on.GetProperty("enabled").GetBoolean(), on.GetProperty("active").GetBoolean(), Str(on, "inactiveReason")));

        await ExpectAsync(
            admin.PutAsJsonAsync(url, new { enabled = true, secrets = new[] { new { name = "apiKey", value = _whatsAppKey } }, version = VersionOf(on) }),
            HttpStatusCode.OK);
        var reloaded = await ExpectAsync(admin.GetAsync(Configuration), HttpStatusCode.OK);

        Assert.DoesNotContain(_whatsAppKey, reloaded.GetRawText(), StringComparison.Ordinal);
        var whatsApp = reloaded.GetProperty("features").EnumerateArray().Single(f => Str(f, "code") == "whatsapp");
        Assert.True(whatsApp.GetProperty("active").GetBoolean());
        var key = Assert.Single(whatsApp.GetProperty("secrets").EnumerateArray());
        Assert.Equal(_whatsAppKey[^4..], Str(key, "last4"));
    }

    private static async Task ImportUnitsAsync(HttpClient admin)
    {
        var job = await UploadDemoFileAsync(admin, "units");
        Assert.Equal(("previewed", (7, 6, 1)), (Status(job), Counts(job)));
        var invalid = Assert.Single(await RowsAsync(admin, job, "invalid"));
        Assert.Equal([("unknown-unit", "convertsTo")], ErrorsOf(invalid));
        // The demo script names the row by this number.
        Assert.Equal((8, "pices"), (invalid.GetProperty("rowNumber").GetInt32(), Str(invalid.GetProperty("values"), "convertsTo")));
        Assert.Empty(await ItemsAsync(admin, "/v1/units"));

        // The fix of the demo script, then the whole file is checked again.
        var fixedRow = await ExpectAsync(
            admin.PatchAsJsonAsync($"{Jobs}/{IdOf(job)}/rows/{IdOf(invalid)}", new { values = new { convertsTo = "pcs" }, version = VersionOf(invalid) }),
            HttpStatusCode.OK);
        Assert.Equal("valid", Str(fixedRow, "status"));
        await ExpectAsync(admin.PostAsync($"{Jobs}/{IdOf(job)}/revalidate", null), HttpStatusCode.Accepted);
        job = await JobAsync(admin, IdOf(job));
        Assert.Equal(("previewed", (7, 7, 0)), (Status(job), Counts(job)));

        var key = Guid.NewGuid().ToString();
        await ExpectAsync(ConfirmAsync(admin, job, key), HttpStatusCode.Accepted);
        // Confirmed again: the same key replays the answer, another key finds the work done.
        await ExpectAsync(ConfirmAsync(admin, job, key), HttpStatusCode.Accepted);
        var again = await ExpectAsync(ConfirmAsync(admin, job), HttpStatusCode.OK);

        Assert.Equal(("completed", (7, 0, 0)), (Status(again), Results(again)));
        var units = await ItemsAsync(admin, "/v1/units?pageSize=100");
        Assert.Equal(["box", "crate", "g", "kg", "l", "ml", "pcs"], units.Select(u => Str(u, "code")));
        Assert.Equal(4, (await ItemsAsync(admin, "/v1/unit-conversions?pageSize=100")).Count);

        var box = IdOf(units.Single(u => Str(u, "code") == "box"));
        var pcs = IdOf(units.Single(u => Str(u, "code") == "pcs"));
        var converted = await ExpectAsync(admin.GetAsync($"/v1/units/convert?quantity=2&fromUnitId={box}&toUnitId={pcs}"), HttpStatusCode.OK);
        Assert.Equal(24m, converted.GetProperty("result").GetDecimal());
    }

    /// <summary>The global Food category is read-only; the company adds its own under it, by hand and by file.</summary>
    private static async Task SetUpCategoriesAsync(HttpClient admin, Guid food)
    {
        var global = Assert.Single(await ItemsAsync(admin, "/v1/categories"));
        Assert.Equal((food, true), (IdOf(global), global.GetProperty("isGlobal").GetBoolean()));
        await ExpectProblemAsync(admin.PutAsJsonAsync($"/v1/categories/{food}", new { name = "Mine", profileCode = "food", version = 0 }), 422, "global-category-read-only");
        await ExpectProblemAsync(admin.DeleteAsync($"/v1/categories/{food}"), 422, "global-category-read-only");
        var own = await CreateAsync(admin, "/v1/categories", new { name = "Dry Fruit Mixes", profileCode = "food", parentId = food });
        Assert.Equal(("Food", false), (Str(own, "parentName"), own.GetProperty("isGlobal").GetBoolean()));

        await ImportDemoFileAsync(admin, "categories", 5);

        var all = await ItemsAsync(admin, "/v1/categories?pageSize=100");
        Assert.Equal(7, all.Count);
        Assert.Equal(["Dry Fruit Mixes", "Festive Sweets", "Savoury Snacks"], all.Where(c => Str(c, "parentName") == "Food").Select(c => Str(c, "name")));
        Assert.Equal(["Gift Boxes", "Pouches"], all.Where(c => Str(c, "parentName") == "Packing Supplies").Select(c => Str(c, "name")));
    }

    private static async Task ExportSuppliersAsync(HttpClient admin)
    {
        using var response = await admin.GetAsync("/v1/exports/suppliers?format=csv");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var lines = Lines(await response.Content.ReadAsByteArrayAsync());
        var file = Lines(DemoFile("suppliers"));

        Assert.Equal(file[0], lines[0]);
        Assert.Equal(
            file.Skip(1).Select(FirstCell).Order(StringComparer.Ordinal),
            lines.Skip(1).Select(FirstCell).Order(StringComparer.Ordinal));
    }

    private async Task ChangeTheDefaultTaxAsync(HttpClient admin)
    {
        await ExpectAsync(admin.PutAsJsonAsync(TaxDefaults, new { cgstRate = 6, sgstRate = 6, igstRate = 12, pricesIncludeTax = false, version = 0 }), HttpStatusCode.OK);
        var reopened = await ExpectAsync(admin.GetAsync(TaxDefaults), HttpStatusCode.OK);
        Assert.Equal((6m, 6m, 12m), Rates(reopened));

        Advance(TimeSpan.FromMinutes(1));
        var changedAt = Factory.Clock.UtcNow;
        await ExpectAsync(
            admin.PutAsJsonAsync(TaxDefaults, new { cgstRate = 9, sgstRate = 9, igstRate = 18, pricesIncludeTax = false, version = VersionOf(reopened) }),
            HttpStatusCode.OK);
        Assert.Equal((9m, 9m, 18m), Rates(await ExpectAsync(admin.GetAsync(TaxDefaults), HttpStatusCode.OK)));

        var history = await ItemsAsync(admin, "/v1/tax/rate-changes");
        Assert.Equal(2, history.Count);
        var latest = history[0];
        Assert.Equal("Nila Admin", Str(latest, "changedByName"));
        Assert.Equal(changedAt, latest.GetProperty("changedAt").GetDateTimeOffset(), TimeSpan.FromMilliseconds(1));
        Assert.Equal((6m, 6m, 12m), Rates(latest.GetProperty("oldRates")));
        Assert.Equal((9m, 9m, 18m), Rates(latest.GetProperty("newRates")));
        Assert.Equal(("default", 0), (Str(latest, "scope"), latest.GetProperty("productsAffected").GetInt32()));
        Assert.True(!history[1].TryGetProperty("oldRates", out var first) || first.ValueKind == JsonValueKind.Null);
    }

    /// <summary>A real sign-in; the client sends the access token it was given.</summary>
    private async Task<HttpClient> SignedInAsync(string email) => Bearer((await SignInAsync(email)).AccessToken);

    /// <summary>Uploads a demo file as it is, after checking its headings against the template the app offers.</summary>
    private static async Task<JsonElement> UploadDemoFileAsync(HttpClient admin, string entity)
    {
        var content = DemoFile(entity);
        var template = await admin.GetByteArrayAsync($"/v1/imports/{entity}/template?format=csv");
        Assert.Equal(Lines(template)[0], Lines(content)[0]);
        return await JobAsync(admin, IdOf(await ExpectAsync(SendFileAsync(admin, entity, content, entity + ".csv"), HttpStatusCode.Created)));
    }

    /// <summary>A demo file whose every row is new and valid.</summary>
    private static async Task ImportDemoFileAsync(HttpClient admin, string entity, int rows)
    {
        var job = await UploadDemoFileAsync(admin, entity);
        Assert.Equal(("previewed", (rows, rows, 0)), (Status(job), Counts(job)));
        var done = await ImportAsync(admin, job);
        Assert.Equal(("completed", (rows, 0, 0)), (Status(done), Results(done)));
    }

    private static byte[] DemoFile(string entity)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Kalgee.sln")))
        {
            dir = dir.Parent;
        }

        return File.ReadAllBytes(Path.Combine(dir?.FullName ?? throw new InvalidOperationException("Kalgee.sln not found."), "docs", "demo", "data", "MS-1.3", entity + ".csv"));
    }

    /// <summary>The lines of a CSV file without a byte order mark. The demo files hold no quoted or multi-line cell.</summary>
    private static string[] Lines(byte[] csv) =>
        Encoding.UTF8.GetString(csv).TrimStart('﻿').Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string FirstCell(string line) => line.Split(',')[0];

    private static (int, int) StaffMeter(JsonElement mine)
    {
        var staff = mine.GetProperty("usage").GetProperty("staff");
        return (staff.GetProperty("used").GetInt32(), staff.GetProperty("max").GetInt32());
    }

    private static (decimal, decimal, decimal) Rates(JsonElement rates) =>
        (rates.GetProperty("cgstRate").GetDecimal(), rates.GetProperty("sgstRate").GetDecimal(), rates.GetProperty("igstRate").GetDecimal());
}
