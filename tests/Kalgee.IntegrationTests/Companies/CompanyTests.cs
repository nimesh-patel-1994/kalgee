using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Domain.Companies;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Companies;

/// <summary>Companies: create, edit, list, status and soft delete (BE-016).</summary>
public sealed class CompanyTests : CompanyTestBase
{
    public CompanyTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-059")]
    public async Task Create_WithATakenGstinOrPan_IsRefused()
    {
        using var platform = await AsAsync(SuperAdminId);
        var first = CompanyBody("Gamma Foods", "AAAAA0000A");
        Assert.Equal("24AAAAA0000A1Z", ((string)first["gstin"]!)[..14]);
        await ExpectAsync(platform.PostAsJsonAsync(Platform, first), HttpStatusCode.Created);

        await ExpectProblemAsync(platform.PostAsJsonAsync(Platform, first), 409, "gstin-taken");

        // The same PAN registered in another state has another GSTIN.
        await ExpectProblemAsync(platform.PostAsJsonAsync(Platform, CompanyBody("Gamma Pune", "AAAAA0000A", "27")), 409, "pan-taken");
        Assert.Equal(3, await CompanyCountAsync());
    }

    [Fact]
    [Trait("Scenario", "BE-T-059")]
    public async Task Create_TwiceAtOnce_StoresOneCompany()
    {
        using var platform = await AsAsync(SuperAdminId);
        var body = CompanyBody("Race Foods", "RACEF1111R");

        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => platform.PostAsJsonAsync(Platform, body)));

        Assert.Single(answers, a => a.StatusCode == HttpStatusCode.Created);
        foreach (var refused in answers.Where(a => a.StatusCode != HttpStatusCode.Created))
        {
            await AssertProblemAsync(refused, 409, "gstin-taken");
        }

        Assert.Equal(3, await CompanyCountAsync());
    }

    [Fact]
    [Trait("Scenario", "BE-T-060")]
    public async Task Create_WithABadGstin_ShowsTheFieldErrorAndStoresNothing()
    {
        using var platform = await AsAsync(SuperAdminId);
        foreach (var gstin in new[] { "NOT-A-GSTIN", "24AAAAA0000A1Z5", "40AAAAA0000A1Z8" })
        {
            var body = CompanyBody("Bad Numbers", "AAAAA0000A");
            body["gstin"] = gstin;

            using var response = await platform.PostAsJsonAsync(Platform, body);

            await AssertProblemAsync(response, 400, "validation-failed");
            Assert.True((await ReadJsonAsync(response)).GetProperty("errors").TryGetProperty("gstin", out _), gstin);
        }

        Assert.Equal(2, await CompanyCountAsync());
    }

    [Fact]
    [Trait("Scenario", "BE-T-061")]
    public async Task Create_WithAPanOtherThanThatOfTheGstin_IsRefused()
    {
        using var platform = await AsAsync(SuperAdminId);
        var body = CompanyBody("Wrong Pan", "AAAAA0000A");
        body["pan"] = "BBBBB0000B";

        using var response = await platform.PostAsJsonAsync(Platform, body);

        await AssertProblemAsync(response, 400, "validation-failed");
        Assert.True((await ReadJsonAsync(response)).GetProperty("errors").TryGetProperty("pan", out _));
    }

    [Fact]
    [Trait("Scenario", "BE-016")]
    public async Task Create_WithMissingOrBadFields_NamesEachField()
    {
        using var platform = await AsAsync(SuperAdminId);
        var body = new
        {
            name = " ",
            gstin = TestCompanies.Gstin("24", "AAAAA0000A"),
            pan = "AAAAA0000A",
            address = new { line1 = "", city = "", pincode = "012345" },
            contactEmail = "nobody",
            contactPhone = "call me",
            currency = "RUPEE",
            timezone = "India Standard Time",
            fyStartMonth = 13,
        };

        using var response = await platform.PostAsJsonAsync(Platform, body);

        await AssertProblemAsync(response, 400, "validation-failed");
        var errors = (await ReadJsonAsync(response)).GetProperty("errors").EnumerateObject().Select(e => e.Name).Order(StringComparer.Ordinal);
        Assert.Equal(
            ["address.city", "address.line1", "address.pincode", "contactEmail", "contactPhone", "currency", "fyStartMonth", "name", "timezone"],
            errors);
        await ExpectProblemAsync(platform.PostAsJsonAsync(Platform, new { name = "No address" }), 400, "validation-failed");
    }

    [Fact]
    [Trait("Scenario", "BE-016")]
    public async Task Create_NormalisesAndDefaults_WritesHistoryAndAudit_AndReplaysTheSameKey()
    {
        using var platform = await AsAsync(SuperAdminId);
        var body = CompanyBody("  Delta Traders ", "DELTA1234D", "27");
#pragma warning disable CA1308 // the server upper-cases it
        body["gstin"] = ((string)body["gstin"]!).ToLowerInvariant();
#pragma warning restore CA1308
        body["pan"] = "delta1234d";
        using var request = new HttpRequestMessage(HttpMethod.Post, Platform) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var key = request.Headers.GetValues("Idempotency-Key").Single();

        using var response = await platform.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await ReadJsonAsync(response);
        var id = created.GetProperty("id").GetGuid();
        Assert.Equal($"{Platform}/{id}", response.Headers.Location?.ToString());
        Assert.Equal("Delta Traders", created.GetProperty("name").GetString());
        Assert.Equal(TestCompanies.Gstin("27", "DELTA1234D"), created.GetProperty("gstin").GetString());
        Assert.Equal("DELTA1234D", created.GetProperty("pan").GetString());
        Assert.Equal("27", created.GetProperty("stateCode").GetString());
        Assert.Equal("Maharashtra", created.GetProperty("stateName").GetString());
        Assert.Equal("trial", created.GetProperty("status").GetString());
        Assert.Equal("INR", created.GetProperty("currency").GetString());
        Assert.Equal("Asia/Kolkata", created.GetProperty("timezone").GetString());
        Assert.Equal(4, created.GetProperty("fyStartMonth").GetInt32());
        Assert.Equal("office@example.test", created.GetProperty("contactEmail").GetString());
        Assert.Equal("Near Test Circle", created.GetProperty("address").GetProperty("line2").GetString());
        Assert.False(created.GetProperty("hasAdmin").GetBoolean());
        Assert.False(created.GetProperty("deleted").GetBoolean());

        using var retry = new HttpRequestMessage(HttpMethod.Post, Platform) { Content = JsonContent.Create(body) };
        retry.Headers.Add("Idempotency-Key", key);
        var replayed = await ExpectAsync(platform.SendAsync(retry), HttpStatusCode.Created);
        Assert.Equal(id, replayed.GetProperty("id").GetGuid());
        Assert.Equal(3, await CompanyCountAsync());

        var history = await ExpectAsync(platform.GetAsync($"{Platform}/{id}/status-history"), HttpStatusCode.OK);
        var first = Assert.Single(history.GetProperty("items").EnumerateArray());
        Assert.False(first.TryGetProperty("fromStatus", out _));
        Assert.Equal("trial", first.GetProperty("toStatus").GetString());
        Assert.Equal("Sam Super", first.GetProperty("changedByName").GetString());

        var audit = Assert.Single(await AuditRowsAsync(), a => a.EntityType == "company" && a.EntityId == id);
        Assert.Equal(("create", SuperAdminId, id), (audit.Action, audit.ActorUserId!.Value, audit.CompanyId!.Value));
    }

    [Fact]
    [Trait("Scenario", "BE-016")]
    public async Task List_FiltersSearchesSortsAndPages()
    {
        using var platform = await AsAsync(SuperAdminId);
        var gamma = (await CreateCompanyAsync(platform, "Gamma Foods", "GAMMA1234G")).GetProperty("id").GetGuid();
        await ExpectAsync(CreateAdminAsync(platform, gamma, "gamma.admin@example.test"), HttpStatusCode.Created);

        async Task<List<string?>> Names(string query) =>
            [.. (await ExpectAsync(platform.GetAsync(Platform + query), HttpStatusCode.OK)).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("name").GetString())];

        Assert.Equal(["Alpha Foods", "Beta Traders", "Gamma Foods"], await Names(string.Empty));
        Assert.Equal(["Gamma Foods", "Beta Traders", "Alpha Foods"], await Names("?sort=-name"));
        Assert.Equal(["Gamma Foods"], await Names("?status=trial"));
        Assert.Equal(["Alpha Foods", "Gamma Foods"], await Names("?q=FOODS"));
        Assert.Equal(["Gamma Foods"], await Names("?q=gamma1234g"));
        Assert.Equal(3, (await Names("?sort=createdAt")).Count);
        Assert.Equal(3, (await Names("?sort=status")).Count);

        var page = await ExpectAsync(platform.GetAsync(Platform + "?page=2&pageSize=2"), HttpStatusCode.OK);
        Assert.Equal(3, page.GetProperty("totalCount").GetInt32());
        Assert.False(page.GetProperty("hasNextPage").GetBoolean());
        var row = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal("Nila Admin", row.GetProperty("adminName").GetString());

        foreach (var bad in new[] { "?sort=gstin", "?sort=-status", "?status=closed", "?pageSize=101" })
        {
            await ExpectProblemAsync(platform.GetAsync(Platform + bad), 400, "validation-failed");
        }

        await ExpectProblemAsync(platform.GetAsync($"{Platform}/{Guid.NewGuid()}"), 404, "not-found");
    }

    [Fact]
    [Trait("Scenario", "BE-T-062")]
    public async Task Suspend_SignsTheCompanyOut_AndReactivateRestoresTheStatus()
    {
        using var platform = await AsAsync(SuperAdminId);
        var session = await SignInAsync(EmailA);
        var mobile = await SignInAsync(EmailA, mobile: true);
        var other = await SignInAsync(EmailB);

        var suspended = await ExpectAsync(StatusAsync(platform, CompanyA, "suspend"), HttpStatusCode.OK);

        Assert.Equal("suspended", suspended.GetProperty("status").GetString());
        Assert.Equal(0, await ActiveSessionCountAsync(AshaId));
        Assert.Equal("company-suspended", (await SessionRowAsync(session.SessionId)).RevokeReason);
        await ExpectProblemAsync(SendAsAsync(session, HttpMethod.Get, "/v1/me"), 401, "session-expired");
        await ExpectProblemAsync(RefreshAsync(mobile), 401, "session-expired");
        await ExpectProblemAsync(LoginResponseAsync(EmailA), 403, "company-suspended");
        await ExpectProblemAsync(LoginResponseAsync(EmailA, "a-wrong-password"), 401, "invalid-credentials");
        await ExpectAsync(SendAsAsync(other, HttpMethod.Get, "/v1/me"), HttpStatusCode.OK);
        await ExpectProblemAsync(StatusAsync(platform, CompanyA, "suspend"), 422, "invalid-status-transition");

        // A session that slipped in while the suspension was saved is refused as well.
        using (var late = await AsAsync(AshaId))
        {
            await ExpectProblemAsync(late.GetAsync("/v1/me"), 401, "session-expired");
        }

        var restored = await ExpectAsync(StatusAsync(platform, CompanyA, "reactivate", "Paid"), HttpStatusCode.OK);
        Assert.Equal("active", restored.GetProperty("status").GetString());
        await SignInAsync(EmailA);
        await ExpectProblemAsync(StatusAsync(platform, CompanyA, "reactivate"), 422, "invalid-status-transition");

        var history = (await ExpectAsync(platform.GetAsync($"{Platform}/{CompanyA}/status-history"), HttpStatusCode.OK)).GetProperty("items");
        Assert.Equal(
            [("suspended", "active", "Paid"), ("active", "suspended", "Payment follow-up")],
            history.EnumerateArray().Select(h => (h.GetProperty("fromStatus").GetString()!, h.GetProperty("toStatus").GetString()!, h.GetProperty("reason").GetString()!)));
        var audit = (await AuditRowsAsync()).Where(a => a.EntityType == "company" && a.EntityId == CompanyA && a.Action == "status-change").ToList();
        Assert.Equal(2, audit.Count);
        Assert.All(audit, a => Assert.Equal((SuperAdminId, CompanyA), (a.ActorUserId!.Value, a.CompanyId!.Value)));
    }

    [Fact]
    [Trait("Scenario", "BE-T-062")]
    public async Task Status_OfATrialCompany_ReturnsToTrial_AndChecksReasonAndVersion()
    {
        using var platform = await AsAsync(SuperAdminId);
        var created = await CreateCompanyAsync(platform, "Trial Foods", "TRIAL1234T");
        var id = created.GetProperty("id").GetGuid();

        await ExpectProblemAsync(StatusAsync(platform, id, "suspend", "  "), 400, "validation-failed");
        await ExpectProblemAsync(platform.PostAsJsonAsync($"{Platform}/{id}/status", new { action = "close", reason = "Because" }), 400, "malformed-request");
        await ExpectProblemAsync(
            platform.PostAsJsonAsync($"{Platform}/{id}/status", new { action = "suspend", reason = "Stale", version = 1 }), 409, "conflict-version");
        var version = created.GetProperty("version").GetInt64();
        await ExpectAsync(platform.PostAsJsonAsync($"{Platform}/{id}/status", new { action = "suspend", reason = "Review", version }), HttpStatusCode.OK);

        var restored = await ExpectAsync(StatusAsync(platform, id, "reactivate"), HttpStatusCode.OK);

        Assert.Equal("trial", restored.GetProperty("status").GetString());
        await ExpectProblemAsync(StatusAsync(platform, Guid.NewGuid(), "suspend"), 404, "not-found");
    }

    [Fact]
    [Trait("Scenario", "BE-T-063")]
    public async Task Update_SuperAdminCorrectsTheGstinWithAudit_AndCompanyUsersAreRefused()
    {
        using var platform = await AsAsync(SuperAdminId);
        var before = await GetCompanyAsync(platform, CompanyA);
        var oldGstin = before.GetProperty("gstin").GetString();
        var newGstin = TestCompanies.Gstin("27", "ALPHA9999A");
        using (var admin = await AsAsync(AshaId))
        {
            await ExpectProblemAsync(admin.PatchAsJsonAsync($"{Platform}/{CompanyA}", new { version = 1, gstin = newGstin }), 403, "forbidden");
        }

        var version = before.GetProperty("version").GetInt64();
        // The new GSTIN carries another PAN, so both must be sent.
        await ExpectProblemAsync(platform.PatchAsJsonAsync($"{Platform}/{CompanyA}", new { version, gstin = newGstin }), 400, "validation-failed");
        await ExpectProblemAsync(platform.PatchAsJsonAsync($"{Platform}/{CompanyA}", new { version, pan = "ALPHA9999A" }), 400, "validation-failed");

        var updated = await ExpectAsync(
            platform.PatchAsJsonAsync($"{Platform}/{CompanyA}", new { version, gstin = newGstin, pan = "ALPHA9999A" }), HttpStatusCode.OK);

        Assert.Equal(newGstin, updated.GetProperty("gstin").GetString());
        Assert.Equal("27", updated.GetProperty("stateCode").GetString());
        var audit = Assert.Single(await AuditRowsAsync(), a => a.EntityType == "company" && a.EntityId == CompanyA && a.Action == "update");
        Assert.Equal((SuperAdminId, CompanyA), (audit.ActorUserId!.Value, audit.CompanyId!.Value));
        var changes = JsonElement.Parse(audit.Changes!);
        Assert.Equal(oldGstin, changes.GetProperty("gstin").GetProperty("old").GetString());
        Assert.Equal(newGstin, changes.GetProperty("gstin").GetProperty("new").GetString());
        await ExpectProblemAsync(platform.PatchAsJsonAsync($"{Platform}/{CompanyA}", new { version, name = "Late" }), 409, "conflict-version");

        // Another company's number is refused on edit as well.
        var betaGstin = (await GetCompanyAsync(platform, CompanyB)).GetProperty("gstin").GetString()!;
        await ExpectProblemAsync(
            platform.PatchAsJsonAsync($"{Platform}/{CompanyA}", new { version = updated.GetProperty("version").GetInt64(), gstin = betaGstin, pan = betaGstin.Substring(2, 10) }),
            409,
            "gstin-taken");
    }

    [Fact]
    [Trait("Scenario", "BE-016")]
    public async Task Update_ChangesOnlyTheFieldsSent()
    {
        using var platform = await AsAsync(SuperAdminId);
        var created = await CreateCompanyAsync(platform, "Edit Foods", "EDITF1234E");
        var id = created.GetProperty("id").GetGuid();

        var updated = await ExpectAsync(
            platform.PatchAsJsonAsync($"{Platform}/{id}", new
            {
                version = created.GetProperty("version").GetInt64(),
                name = "Edited Foods",
                address = new { line1 = "9 New Road", city = "New City", pincode = "400001" },
                currency = "usd",
                fyStartMonth = 1,
            }),
            HttpStatusCode.OK);

        Assert.Equal("Edited Foods", updated.GetProperty("name").GetString());
        Assert.Equal("USD", updated.GetProperty("currency").GetString());
        Assert.Equal(1, updated.GetProperty("fyStartMonth").GetInt32());
        Assert.Equal(JsonValueKind.Null, updated.GetProperty("address").GetProperty("line2").ValueKind);
        Assert.Equal(created.GetProperty("gstin").GetString(), updated.GetProperty("gstin").GetString());
        Assert.Equal("+919811111111", updated.GetProperty("contactPhone").GetString());
        await ExpectProblemAsync(platform.PatchAsJsonAsync($"{Platform}/{Guid.NewGuid()}", new { version = 1 }), 404, "not-found");
    }

    [Fact]
    [Trait("Scenario", "BE-T-064")]
    public async Task Delete_HidesTheCompany_KeepsItsNumbersAndStopsItsUsers()
    {
        using var platform = await AsAsync(SuperAdminId);
        var session = await SignInAsync(EmailA);
        var gstin = (await GetCompanyAsync(platform, CompanyA)).GetProperty("gstin").GetString()!;

        await ExpectAsync(platform.DeleteAsync($"{Platform}/{CompanyA}"), HttpStatusCode.NoContent);

        var list = (await ExpectAsync(platform.GetAsync(Platform), HttpStatusCode.OK)).GetProperty("items");
        Assert.DoesNotContain(list.EnumerateArray(), c => c.GetProperty("id").GetGuid() == CompanyA);
        var all = (await ExpectAsync(platform.GetAsync(Platform + "?includeDeleted=true"), HttpStatusCode.OK)).GetProperty("items");
        Assert.True(all.EnumerateArray().Single(c => c.GetProperty("id").GetGuid() == CompanyA).GetProperty("deleted").GetBoolean());
        Assert.True((await GetCompanyAsync(platform, CompanyA)).GetProperty("deleted").GetBoolean());

        var again = CompanyBody("Second Alpha", gstin.Substring(2, 10));
        again["gstin"] = gstin;
        await ExpectProblemAsync(platform.PostAsJsonAsync(Platform, again), 409, "gstin-taken");

        await ExpectProblemAsync(SendAsAsync(session, HttpMethod.Get, "/v1/me"), 401, "session-expired");
        await ExpectProblemAsync(LoginResponseAsync(EmailA), 403, "company-suspended");
        Assert.Equal("company-deleted", (await SessionRowAsync(session.SessionId)).RevokeReason);
        Assert.Equal(CompanyStatus.Active, (await CompanyRowAsync(CompanyA)).Status);

        await ExpectProblemAsync(platform.DeleteAsync($"{Platform}/{CompanyA}"), 404, "not-found");
        await ExpectProblemAsync(platform.PatchAsJsonAsync($"{Platform}/{CompanyA}", new { version = 1, name = "Back" }), 404, "not-found");
        await ExpectProblemAsync(StatusAsync(platform, CompanyA, "suspend"), 404, "not-found");
        await ExpectProblemAsync(CreateAdminAsync(platform, CompanyA, "late.admin@example.test"), 404, "not-found");
        var audit = Assert.Single(await AuditRowsAsync(), a => a.EntityType == "company" && a.Action == "delete");
        Assert.Equal((SuperAdminId, CompanyA), (audit.ActorUserId!.Value, audit.CompanyId!.Value));
    }

    [Fact]
    [Trait("Scenario", "BE-016")]
    public async Task Logo_IsReadByItsOwnCompanyOnly()
    {
        using var platform = await AsAsync(SuperAdminId);
        using var admin = await AsAsync(AshaId);
        using var otherAdmin = await AsAsync(ChitraId);
        Guid logo;
        using (var form = Upload(Png(512), "logo.png", "company-logo"))
        {
            logo = (await ExpectAsync(platform.PostAsync("/v1/files", form), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        }

        var avatar = await UploadAsync(platform);
        var version = (await GetCompanyAsync(platform, CompanyA)).GetProperty("version").GetInt64();
        await ExpectProblemAsync(admin.GetAsync($"/v1/files/{logo}"), 404, "not-found");
        await ExpectProblemAsync(platform.PatchAsJsonAsync($"{Platform}/{CompanyA}", new { version, logoFileId = avatar }), 400, "validation-failed");
        var badCreate = CompanyBody("Logo Foods", "LOGOF1234L");
        badCreate["logoFileId"] = Guid.NewGuid();
        await ExpectProblemAsync(platform.PostAsJsonAsync(Platform, badCreate), 400, "validation-failed");

        var updated = await ExpectAsync(platform.PatchAsJsonAsync($"{Platform}/{CompanyA}", new { version, logoFileId = logo }), HttpStatusCode.OK);

        Assert.Equal(logo, updated.GetProperty("logoFileId").GetGuid());
        using (var download = await admin.GetAsync($"/v1/files/{logo}"))
        {
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        }

        var me = await ExpectAsync(admin.GetAsync("/v1/me"), HttpStatusCode.OK);
        Assert.Equal(logo, me.GetProperty("company").GetProperty("logoFileId").GetGuid());
        await ExpectProblemAsync(otherAdmin.GetAsync($"/v1/files/{logo}"), 404, "not-found");
        // Another platform file stays out of reach.
        await ExpectProblemAsync(admin.GetAsync($"/v1/files/{avatar}"), 404, "not-found");

        await ExpectAsync(
            platform.PatchAsJsonAsync($"{Platform}/{CompanyA}", new { version = updated.GetProperty("version").GetInt64(), logoFileId = (Guid?)null }),
            HttpStatusCode.OK);
        await ExpectProblemAsync(admin.GetAsync($"/v1/files/{logo}"), 404, "not-found");
    }

    [Fact]
    [Trait("Scenario", "BE-T-072")]
    public async Task GstStates_ArePagedForAnySignedInUser()
    {
        using var admin = await AsAsync(AshaId);
        using var anonymous = Anonymous();

        var page = await ExpectAsync(admin.GetAsync("/v1/reference/gst-states?pageSize=100"), HttpStatusCode.OK);

        var states = page.GetProperty("items").EnumerateArray().ToDictionary(s => s.GetProperty("code").GetString()!, s => s.GetProperty("name").GetString());
        Assert.Equal(40, page.GetProperty("totalCount").GetInt32());
        Assert.Equal(40, states.Count);
        Assert.Equal("Gujarat", states["24"]);
        Assert.Equal("Maharashtra", states["27"]);
        var first = await ExpectAsync(admin.GetAsync("/v1/reference/gst-states"), HttpStatusCode.OK);
        Assert.Equal(25, first.GetProperty("items").GetArrayLength());
        Assert.True(first.GetProperty("hasNextPage").GetBoolean());
        Assert.Equal("01", first.GetProperty("items")[0].GetProperty("code").GetString());
        await ExpectProblemAsync(anonymous.GetAsync("/v1/reference/gst-states"), 401, "unauthenticated");
    }
}
