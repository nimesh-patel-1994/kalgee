using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Domain.Access;
using Kalgee.Domain.Audit;
using Kalgee.IntegrationTests.Companies;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Platform;

/// <summary>Names for the ids in audit entries (TS-023, BE-T-134), in the company's trail and in the platform's log.</summary>
[Trait("Batch", "WB-1.2.4")]
[Trait("Scenario", "BE-T-134")]
public sealed class AuditLabelTests : CompanyTestBase
{
    public AuditLabelTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    public async Task CompanyTrail_NamesItsCompanyAdminRolePhotoLogoAndRoles()
    {
        var platform = await AsAsync(SuperAdminId);
        var asha = await AsAsync(AshaId);
        var photo = await UploadAsync(asha);
        var mine = (await ExpectAsync(asha.GetAsync("/v1/me"), HttpStatusCode.OK)).GetProperty("version").GetInt64();
        await ExpectAsync(asha.PatchAsJsonAsync("/v1/me", new { photoFileId = photo, version = mine }), HttpStatusCode.OK);
        using var form = Upload(Png(1024), "logo.png", "company-logo");
        var logo = (await ExpectAsync(platform.PostAsync("/v1/files", form), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        var version = (await GetCompanyAsync(platform, CompanyA)).GetProperty("version").GetInt64();
        await ExpectAsync(platform.PatchAsJsonAsync($"{Platform}/{CompanyA}", new { version, logoFileId = logo }), HttpStatusCode.OK);
        var roleId = await AddRoleAsync(CompanyA, "Viewer", "staff:view");
        var staffId = (await ExpectAsync(CreateStaffAsync(await AsAsync(AshaId), "label.staff@example.test", roleId), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        // The Admin's own entry holds the admin role given at creation.
        await AddEntryAsync(CompanyA, AshaId, ("adminRoleId", AdminRole.FullAccessId));

        var entries = await ItemsAsync(await AsAsync(AshaId), "/v1/audit-log");

        Assert.All(entries, e => Assert.Equal("Alpha Foods", Label(e, CompanyA)));
        Assert.Contains(entries, e => Label(e, photo) == "photo.png");
        Assert.Contains(entries, e => Label(e, logo) == "logo.png");
        Assert.Contains(entries, e => Label(e, AdminRole.FullAccessId) is { Length: > 0 });
        // The role link of the staff member, a list of ids.
        Assert.Contains(entries, e => e.GetProperty("entityId").GetGuid() == staffId && Label(e, roleId) == "Viewer");
    }

    [Fact]
    public async Task CompanyTrail_GivesNoLabelToAnotherCompanysOrAMissingRecord_ThePlatformLogNamesThem()
    {
        var foreignPhoto = await UploadAsync(await AsAsync(ChitraId));
        var foreignRole = await AddRoleAsync(CompanyB, "Foreign role", "staff:view");
        var missing = Guid.NewGuid();
        var changes = new (string, object)[]
        {
            ("companyId", CompanyB), ("userId", BharatId), ("photoFileId", foreignPhoto), ("roleIds", new[] { foreignRole, missing }),
            // Not a company logo, so the field name does not open it.
            ("logoFileId", foreignPhoto), ("adminRoleId", missing),
        };
        await AddEntryAsync(CompanyA, AshaId, changes);
        await AddEntryAsync(CompanyA, AshaId, AuditActorKind.SuperAdmin, changes);

        var own = await ItemsAsync(await AsAsync(AshaId), $"/v1/audit-log?entityId={AshaId}");

        // Only the company itself and its Admin's own admin role are named.
        var allowed = new[] { CompanyA.ToString(), AdminRole.FullAccessId.ToString() };
        Assert.All(own, e => Assert.Equal("Alpha Foods", Label(e, CompanyA)));
        Assert.All(own, e => Assert.Subset(allowed.ToHashSet(), e.GetProperty("labels").EnumerateObject().Select(l => l.Name).ToHashSet()));

        // Logged in as the company, the Super Admin reads the company's trail with the company's view of it.
        var (loginAs, _) = await LoginAsAsync(await AsAsync(SuperAdminId), CompanyA);
        Assert.All(await ItemsAsync(loginAs, $"/v1/audit-log?entityId={AshaId}"), e => Assert.Null(Label(e, foreignRole)));

        var platformEntry = Assert.Single(
            await ItemsAsync(await AsAsync(SuperAdminId), $"/v1/platform/audit-log?companyId={CompanyA}"),
            e => e.GetProperty("entityId").ValueKind == JsonValueKind.String && e.GetProperty("entityId").GetGuid() == AshaId);
        Assert.Equal("Alpha Foods", Label(platformEntry, CompanyA));
        Assert.Equal("Beta Traders", Label(platformEntry, CompanyB));
        Assert.Equal("Bharat Staff", Label(platformEntry, BharatId));
        Assert.Equal("photo.png", Label(platformEntry, foreignPhoto));
        Assert.Equal("Foreign role", Label(platformEntry, foreignRole));
        Assert.Null(Label(platformEntry, missing));
    }

    private static string? Label(JsonElement entry, Guid id) =>
        entry.GetProperty("labels").TryGetProperty(id.ToString(), out var name) ? name.GetString() : null;

    private static async Task<List<JsonElement>> ItemsAsync(HttpClient client, string url) =>
        [.. (await ExpectAsync(client.GetAsync(url), HttpStatusCode.OK)).GetProperty("items").EnumerateArray()];

    private Task AddEntryAsync(Guid companyId, Guid entityId, params (string Field, object Value)[] changes) =>
        AddEntryAsync(companyId, entityId, AuditActorKind.CompanyAdmin, changes);

    /// <summary>An entry written straight to the trail, so that it can hold any id.</summary>
    private async Task AddEntryAsync(Guid companyId, Guid entityId, AuditActorKind actor, params (string Field, object Value)[] changes)
    {
        await using var db = Factory.CreateDbContext(companyId);
        db.AuditLog.Add(new AuditLogEntry
        {
            CompanyId = companyId,
            OccurredAt = Factory.Clock.UtcNow.AddSeconds(-1),
            ActorRoleKind = actor,
            EntityType = "user",
            EntityId = entityId,
            Action = "update",
            Changes = JsonSerializer.Serialize(changes.ToDictionary(c => c.Field, c => new Dictionary<string, object?> { ["old"] = null, ["new"] = c.Value })),
        });
        await db.SaveChangesAsync();
    }
}
