using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.Companies;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Platform;

/// <summary>Announcements and maintenance notices, shown until dismissed (TS-011 step 5, REQ-014). The clock starts on 2026-11-15.</summary>
[Trait("Batch", "WB-1.2.3")]
[Trait("Scenario", "BE-T-085")]
public sealed class AnnouncementTests : CompanyTestBase
{
    private const string Manage = "/v1/platform/announcements";
    private const string Active = "/v1/announcements/active";

    public AnnouncementTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    public async Task MaintenanceNotice_IsShownToEachCompanyUserUntilThatUserDismissesIt()
    {
        var platform = await AsAsync(SuperAdminId);
        var notice = await PublishAsync(platform, "maintenance", "  Maintenance on Sunday  ");
        var id = notice.GetProperty("id").GetGuid();
        var asha = await AsAsync(AshaId);

        Assert.Equal([id], await ShownAsync(asha));
        // Signing in again does not hide it; only dismissing does.
        Assert.Equal([id], await ShownAsync(await AsAsync(AshaId)));
        await ExpectAsync(DismissAsync(asha, id), HttpStatusCode.NoContent);
        await ExpectAsync(DismissAsync(asha, id), HttpStatusCode.NoContent);

        Assert.Empty(await ShownAsync(asha));
        Assert.Empty(await ShownAsync(await AsAsync(AshaId)));
        Assert.Equal([id], await ShownAsync(await AsAsync(ChitraId)));
        Assert.Equal([id], await ShownAsync(await AsAsync(BharatId)));
        Assert.Equal("Maintenance on Sunday", notice.GetProperty("title").GetString());
    }

    [Fact]
    public async Task OnlyRunningOnesAreShown_MaintenanceFirst()
    {
        var platform = await AsAsync(SuperAdminId);
        var news = (await PublishAsync(platform, "announcement", "News", startsAt: "2026-11-15T00:00:00Z")).GetProperty("id").GetGuid();
        var notice = (await PublishAsync(platform, "maintenance", "Notice", startsAt: "2026-11-01T00:00:00Z")).GetProperty("id").GetGuid();
        var later = (await PublishAsync(platform, "maintenance", "Later", startsAt: "2026-11-16T05:30:00+05:30")).GetProperty("id").GetGuid();
        await PublishAsync(platform, "announcement", "Over", startsAt: "2026-11-01T00:00:00Z", endsAt: "2026-11-02T00:00:00Z");
        var asha = await AsAsync(AshaId);

        Assert.Equal([notice, news], await ShownAsync(asha));
        // Not yet running: the user cannot know it.
        await ExpectProblemAsync(DismissAsync(asha, later), 404, "not-found");
        await ExpectProblemAsync(DismissAsync(asha, Guid.NewGuid()), 404, "not-found");

        Advance(TimeSpan.FromDays(1));
        Assert.Equal([later, notice, news], await ShownAsync(await AsAsync(AshaId)));
    }

    [Fact]
    public async Task EditingAndEnding_NeedTheCurrentVersion_AndAreAudited()
    {
        var platform = await AsAsync(SuperAdminId);
        var created = await PublishAsync(platform, "announcement", "News");
        var url = $"{Manage}/{created.GetProperty("id").GetGuid()}";
        var version = created.GetProperty("version").GetInt64();
        var ended = new { kind = "announcement", title = "News", body = "Dummy text.", startsAt = "2026-11-01T00:00:00Z", endsAt = "2026-11-15T00:00:00Z", version };

        var saved = await ExpectAsync(platform.PutAsJsonAsync(url, ended), HttpStatusCode.OK);

        Assert.Equal("2026-11-15T00:00:00+00:00", saved.GetProperty("endsAt").GetString());
        Assert.Empty(await ShownAsync(await AsAsync(AshaId)));
        await ExpectProblemAsync(platform.PutAsJsonAsync(url, ended), 409, "conflict-version");
        await ExpectProblemAsync(platform.PutAsJsonAsync($"{Manage}/{Guid.NewGuid()}", ended), 404, "not-found");
        var list = await ExpectAsync(platform.GetAsync(Manage), HttpStatusCode.OK);
        Assert.Equal(1, list.GetProperty("totalCount").GetInt32());
        Assert.Equal(
            ["create", "update"],
            (await AuditRowsAsync()).Where(a => a.EntityType == "announcement").Select(a => a.Action));
    }

    [Fact]
    public async Task InvalidText_OrAnEndBeforeTheStart_IsRefused()
    {
        var platform = await AsAsync(SuperAdminId);
        var start = "2026-11-15T00:00:00Z";

        foreach (var body in new object[]
        {
            new { kind = "announcement", title = " ", body = "Dummy text.", startsAt = start },
            new { kind = "announcement", title = new string('t', 121), body = "Dummy text.", startsAt = start },
            new { kind = "announcement", title = "News", body = new string('b', 2001), startsAt = start },
            new { kind = "announcement", title = "News", body = "Dummy text.", startsAt = start, endsAt = start },
        })
        {
            await ExpectProblemAsync(platform.PostAsJsonAsync(Manage, body), 400, "validation-failed");
        }
    }

    [Fact]
    public async Task ManagingIsForTheSuperAdmin_AndDismissingForCompanyUsers()
    {
        var platform = await AsAsync(SuperAdminId);
        var id = (await PublishAsync(platform, "maintenance", "Notice")).GetProperty("id").GetGuid();
        var asha = await AsAsync(AshaId);
        var (actingAs, _) = await LoginAsAsync(platform, CompanyA);

        await ExpectProblemAsync(asha.GetAsync(Manage), 403, "forbidden");
        await ExpectProblemAsync(asha.PostAsJsonAsync(Manage, new { kind = "announcement", title = "News", body = "Dummy text.", startsAt = "2026-11-15T00:00:00Z" }), 403, "forbidden");
        Assert.Empty(await ShownAsync(platform));
        await ExpectProblemAsync(DismissAsync(platform, id), 403, "forbidden");
        Assert.Equal([id], await ShownAsync(actingAs));
        await ExpectProblemAsync(DismissAsync(actingAs, id), 403, "forbidden");
        using var anonymous = Anonymous();
        await ExpectProblemAsync(anonymous.GetAsync(Active), 401, "unauthenticated");
    }

    private static Task<JsonElement> PublishAsync(HttpClient platform, string kind, string title, string startsAt = "2026-11-01T00:00:00Z", string? endsAt = null) =>
        ExpectAsync(platform.PostAsJsonAsync(Manage, new { kind, title, body = "Dummy text.", startsAt, endsAt }), HttpStatusCode.Created);

    private static Task<HttpResponseMessage> DismissAsync(HttpClient client, Guid id) => client.PostAsync($"/v1/announcements/{id}/dismiss", null);

    private static async Task<List<Guid>> ShownAsync(HttpClient client) =>
        [.. (await ExpectAsync(client.GetAsync(Active), HttpStatusCode.OK)).GetProperty("items").EnumerateArray().Select(a => a.GetProperty("id").GetGuid())];
}
