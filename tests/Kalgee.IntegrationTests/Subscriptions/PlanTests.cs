using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Subscriptions;

/// <summary>The five plan operations (TS-008 step 1, REQ-008).</summary>
[Trait("Batch", "WB-1.2.1")]
[Trait("Scenario", "BE-T-076")]
public sealed class PlanTests : SubscriptionTestBase
{
    public PlanTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    public async Task Create_WithThreeCycles_KeepsPriceTrialAndLimitsOfEach()
    {
        var platform = await AsAsync(SuperAdminId);
        var body = new
        {
            name = "  Growth  ",
            planType = "inventory_ecommerce",
            cycles = new object[]
            {
                new { cycle = "yearly", price = 4999.50m, trialDays = 0, graceDays = 15, ecommerce = true, modules = new[] { "products", "stock" }, apiRequestsPerMinute = 1200 },
                Cycle("weekly", 149, trialDays: 3, graceDays: 1, maxStaff: 2),
                Cycle("monthly", 499, trialDays: 14, graceDays: 3, maxStaff: null),
            },
        };

        using var response = await platform.PostAsJsonAsync(Plans, body);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await ReadJsonAsync(response);
        Assert.Equal($"{Plans}/{created.GetProperty("id").GetGuid()}", response.Headers.Location!.ToString());
        var read = await ExpectAsync(platform.GetAsync(response.Headers.Location), HttpStatusCode.OK);
        Assert.Equal(("Growth", "inventory_ecommerce", false), (Text(read, "name"), Text(read, "planType"), read.GetProperty("archived").GetBoolean()));
        var cycles = read.GetProperty("cycles").EnumerateArray().ToList();
        Assert.Equal(["weekly", "monthly", "yearly"], cycles.Select(c => Text(c, "cycle")));
        Assert.Equal([149m, 499m, 4999.50m], cycles.Select(c => c.GetProperty("price").GetDecimal()));
        Assert.Equal([3, 14, 0], cycles.Select(c => c.GetProperty("trialDays").GetInt32()));
        Assert.Equal([1, 3, 15], cycles.Select(c => c.GetProperty("graceDays").GetInt32()));
        Assert.Equal(2, cycles[0].GetProperty("maxStaff").GetInt32());
        Assert.Equal(JsonValueKind.Null, cycles[1].GetProperty("maxStaff").ValueKind);
        Assert.Equal(1200, cycles[2].GetProperty("apiRequestsPerMinute").GetInt32());
        Assert.True(cycles[2].GetProperty("ecommerce").GetBoolean());
        Assert.Equal(["products", "stock"], cycles[2].GetProperty("modules").EnumerateArray().Select(m => m.GetString()));
        Assert.Contains(await AuditRowsAsync(), a => a.EntityType == "plan" && a.Action == "create" && a.CompanyId == null);
    }

    [Fact]
    public async Task Update_ChangesTheCyclesAndNeedsTheCurrentVersion()
    {
        var platform = await AsAsync(SuperAdminId);
        var id = await CreatePlanAsync(platform, "Starter", Cycle("weekly"), Cycle("monthly"));
        var url = $"{Plans}/{id}";
        var version = (await ExpectAsync(platform.GetAsync(url), HttpStatusCode.OK)).GetProperty("version").GetInt64();
        var change = new { name = "Starter", planType = "inventory", version, cycles = new[] { Cycle("monthly", 599), Cycle("yearly", 5999) } };

        var updated = await ExpectAsync(platform.PutAsJsonAsync(url, change), HttpStatusCode.OK);

        Assert.Equal(["monthly", "yearly"], updated.GetProperty("cycles").EnumerateArray().Select(c => Text(c, "cycle")));
        Assert.Equal(599, updated.GetProperty("cycles")[0].GetProperty("price").GetDecimal());
        // Only the cycles changed, and still the old version is stale.
        Assert.NotEqual(version, updated.GetProperty("version").GetInt64());
        await ExpectProblemAsync(platform.PutAsJsonAsync(url, change), 409, "conflict-version");
        await ExpectProblemAsync(platform.PostAsJsonAsync($"{url}/archive", new { version }), 409, "conflict-version");
    }

    /// <summary>REQ-NFR-005 AC-1, the recording half for plan prices: old value, new value, user and time.</summary>
    [Fact]
    public async Task Update_OfAPrice_IsInTheAuditTrailWithOldAndNewValueAndActor()
    {
        var platform = await AsAsync(SuperAdminId);
        var id = await CreatePlanAsync(platform, "Starter", Cycle("monthly", 499));
        var url = $"{Plans}/{id}";
        var version = (await ExpectAsync(platform.GetAsync(url), HttpStatusCode.OK)).GetProperty("version").GetInt64();

        await ExpectAsync(platform.PutAsJsonAsync(url, new { name = "Starter", planType = "inventory", version, cycles = new[] { Cycle("monthly", 599) } }), HttpStatusCode.OK);

        var entry = Assert.Single(await AuditRowsAsync(), a => a.EntityType == "planCycle" && a.Action == "update");
        Assert.Equal((Guid?)SuperAdminId, entry.ActorUserId);
        Assert.NotEqual(default, entry.OccurredAt);
        using var changes = JsonDocument.Parse(entry.Changes!);
        var price = changes.RootElement.GetProperty("price");
        Assert.Equal((499m, 599m), (price.GetProperty("old").GetDecimal(), price.GetProperty("new").GetDecimal()));
    }

    [Fact]
    public async Task Names_AreUniqueWithoutRegardToCase()
    {
        var platform = await AsAsync(SuperAdminId);
        await CreatePlanAsync(platform, "Starter");
        var other = await CreatePlanAsync(platform, "Growth");

        await ExpectProblemAsync(platform.PostAsJsonAsync(Plans, PlanBody("STARTER")), 409, "plan-name-taken");
        var version = (await ExpectAsync(platform.GetAsync($"{Plans}/{other}"), HttpStatusCode.OK)).GetProperty("version").GetInt64();
        await ExpectProblemAsync(
            platform.PutAsJsonAsync($"{Plans}/{other}", new { name = "starter", planType = "inventory", version, cycles = new[] { Cycle() } }),
            409,
            "plan-name-taken");
    }

    [Fact]
    public async Task Create_Concurrently_OneNameIsTakenOnce()
    {
        var platform = await AsAsync(SuperAdminId);

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => platform.PostAsJsonAsync(Plans, PlanBody("Racing"))));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        foreach (var response in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
        {
            await AssertProblemAsync(response, 409, "plan-name-taken");
        }
    }

    [Fact]
    public async Task Ecommerce_OnAnInventoryPlan_IsRefused()
    {
        var platform = await AsAsync(SuperAdminId);

        await ExpectProblemAsync(platform.PostAsJsonAsync(Plans, PlanBody("Shop", Cycle(ecommerce: true))), 422, "ecommerce-not-in-plan-type");
    }

    [Fact]
    public async Task Create_WithInvalidFields_IsAValidationProblemAndSavesNothing()
    {
        var platform = await AsAsync(SuperAdminId);
        object[] bodies =
        [
            PlanBody(string.Empty),
            PlanBody(new string('n', 81)),
            new { name = "No cycles", planType = "inventory", cycles = Array.Empty<object>() },
            new { name = "Null cycle", planType = "inventory", cycles = new object?[] { null } },
            PlanBody("Twice", Cycle("monthly"), Cycle("monthly")),
            PlanBody("Negative", Cycle(price: -1)),
            PlanBody("Paise", Cycle(price: 1.005m)),
            PlanBody("Huge", Cycle(price: 100_000_000_000_000_000m)),
            PlanBody("Long trial", Cycle(trialDays: 367)),
            PlanBody("Long grace", Cycle(graceDays: 91)),
            PlanBody("Staff", Cycle(maxStaff: -1)),
            PlanBody("Module", Cycle(modules: ["payroll_nowhere"])),
            PlanBody("Module twice", Cycle(modules: ["stock", "stock"])),
            new { name = "No price", planType = "inventory", cycles = new[] { new { cycle = "monthly", trialDays = 0, graceDays = 0, ecommerce = false, modules = Array.Empty<string>() } } },
            new { name = "Type", planType = "everything", cycles = new[] { Cycle() } },
        ];

        foreach (var body in bodies)
        {
            using var response = await platform.PostAsJsonAsync(Plans, body);
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{JsonSerializer.Serialize(body)}: {(int)response.StatusCode}");
        }

        Assert.Equal(0, (await ExpectAsync(platform.GetAsync(Plans), HttpStatusCode.OK)).GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task ListAndArchive_FilterByTypeNameAndArchived()
    {
        var platform = await AsAsync(SuperAdminId);
        var old = await CreatePlanAsync(platform, "alpha old");
        await CreatePlanAsync(platform, "Beta");
        await ExpectAsync(
            platform.PostAsJsonAsync(Plans, new { name = "Gamma shop", planType = "inventory_ecommerce", cycles = new[] { Cycle(ecommerce: true) } }),
            HttpStatusCode.Created);
        var version = (await ExpectAsync(platform.GetAsync($"{Plans}/{old}"), HttpStatusCode.OK)).GetProperty("version").GetInt64();

        var archived = await ExpectAsync(platform.PostAsJsonAsync($"{Plans}/{old}/archive", new { version }), HttpStatusCode.OK);

        Assert.True(archived.GetProperty("archived").GetBoolean());
        Assert.Equal(["Beta", "Gamma shop"], await NamesAsync(platform, string.Empty));
        Assert.Equal(["alpha old", "Beta", "Gamma shop"], await NamesAsync(platform, "?includeArchived=true"));
        Assert.Equal(["Gamma shop"], await NamesAsync(platform, "?planType=inventory_ecommerce"));
        Assert.Equal(["alpha old"], await NamesAsync(platform, "?q=ALPHA&includeArchived=true"));
        Assert.Equal(["Gamma shop"], await NamesAsync(platform, "?pageSize=1&page=2"));
        await ExpectProblemAsync(platform.GetAsync($"{Plans}?planType=other"), 400, "validation-failed");
        await ExpectProblemAsync(platform.GetAsync($"{Plans}/{Guid.NewGuid()}"), 404, "not-found");
    }

    [Fact]
    public async Task Create_RepeatedWithTheSameKey_MakesOnePlan()
    {
        var platform = await AsAsync(SuperAdminId);
        var key = Guid.NewGuid().ToString();

        var ids = new List<Guid>();
        for (var i = 0; i < 2; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Plans) { Content = JsonContent.Create(PlanBody("Once")) };
            request.Headers.Add("Idempotency-Key", key);
            ids.Add((await ExpectAsync(platform.SendAsync(request), HttpStatusCode.Created)).GetProperty("id").GetGuid());
        }

        Assert.Equal(ids[0], ids[1]);
        Assert.Equal(["Once"], await NamesAsync(platform, string.Empty));
    }

    [Fact]
    public async Task PlansAndSubscriptions_AreForTheSuperAdminOnly()
    {
        var platform = await AsAsync(SuperAdminId);
        var plan = await CreatePlanAsync(platform, "Starter");
        var admin = await AsAsync(AshaId);
        var (actingAs, _) = await LoginAsAsync(platform, CompanyA);

        foreach (var client in new[] { admin, actingAs })
        {
            await ExpectProblemAsync(client.GetAsync(Plans), 403, "forbidden");
            await ExpectProblemAsync(client.PostAsJsonAsync(Plans, PlanBody("Mine")), 403, "forbidden");
            await ExpectProblemAsync(client.GetAsync(SubscriptionRoute(CompanyA)), 403, "forbidden");
            await ExpectProblemAsync(ActAsync(client, CompanyA, new { action = "assign", reason = "Mine", planId = plan, cycle = "monthly" }), 403, "forbidden");
            await ExpectProblemAsync(client.GetAsync($"{SubscriptionRoute(CompanyA)}/events"), 403, "forbidden");
        }

        using var anonymous = Anonymous();
        await ExpectProblemAsync(anonymous.GetAsync(Plans), 401, "unauthenticated");
    }

    private static async Task<List<string>> NamesAsync(HttpClient platform, string query) =>
        [.. (await ExpectAsync(platform.GetAsync(Plans + query), HttpStatusCode.OK)).GetProperty("items").EnumerateArray().Select(p => Text(p, "name"))];
}
