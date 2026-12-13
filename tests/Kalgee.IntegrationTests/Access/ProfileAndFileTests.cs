using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Application.Auth;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Access;

public sealed class ProfileAndFileTests : AccessTestBase
{
    private const int Limit = 2 * 1024 * 1024;

    public ProfileAndFileTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "SEC-BE-025")]
    public async Task Upload_PurchaseFiles_NeedTheirOwnPermission_AndOnlyTheBillMayBeAPdf()
    {
        var buyerRole = await AddRoleAsync(CompanyA, "Buyer", "goods_receipts:create", "purchase_bills:create");
        var buyerId = await AddStaffAsync(CompanyA, "Buyer One", buyerRole);
        var otherId = await AddStaffAsync(CompanyA, "Other One");
        var pdf = "%PDF-1.7 sample"u8.ToArray();

        using var other = await AsAsync(otherId);
        foreach (var purpose in new[] { "delivery-photo", "purchase-bill" })
        {
            using var form = Upload(Png(1024), purpose: purpose);
            using var refused = await other.PostAsync("/v1/files", form);
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        }

        using var buyer = await AsAsync(buyerId);
        using (var form = Upload(TestImages.Noise(40, 40), purpose: "delivery-photo"))
        {
            await ExpectAsync(buyer.PostAsync("/v1/files", form), HttpStatusCode.Created);
        }

        using (var form = Upload(pdf, "bill.pdf", "purchase-bill"))
        {
            await ExpectAsync(buyer.PostAsync("/v1/files", form), HttpStatusCode.Created);
        }

        using (var form = Upload(pdf, "photo.pdf", "delivery-photo"))
        {
            await ExpectProblemAsync(buyer.PostAsync("/v1/files", form), 415, "unsupported-media-type");
        }
    }

    [Fact]
    [Trait("Scenario", "BE-T-055")]
    public async Task Upload_AcceptsImagesUpToTwoMegabytes_ByContent()
    {
        using var client = await AsAsync(AshaId);
        var image = Png(1536 * 1024);

        using (var form = Upload(image, "..\\folder/me.png"))
        {
            var created = await ExpectAsync(client.PostAsync("/v1/files", form), HttpStatusCode.Created);
            Assert.Equal("image/png", created.GetProperty("contentType").GetString());
            Assert.Equal("avatar", created.GetProperty("purpose").GetString());
            Assert.Equal(image.Length, created.GetProperty("sizeBytes").GetInt64());
            Assert.Equal("me.png", created.GetProperty("originalName").GetString());

            using var download = await client.GetAsync($"/v1/files/{created.GetProperty("id").GetGuid()}");
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
            Assert.Equal("image/png", download.Content.Headers.ContentType?.MediaType);
            Assert.StartsWith("inline", download.Content.Headers.ContentDisposition?.ToString(), StringComparison.Ordinal);
            Assert.Equal("nosniff", Assert.Single(download.Headers.GetValues("X-Content-Type-Options")));
            Assert.Equal(image, await download.Content.ReadAsByteArrayAsync());
        }

        // Exactly the limit passes; one byte more, and a 3 MB file, do not.
        using (var form = Upload(Png(Limit)))
        {
            await ExpectAsync(client.PostAsync("/v1/files", form), HttpStatusCode.Created);
        }

        foreach (var size in new[] { Limit + 1, 3 * 1024 * 1024 })
        {
            using var form = Upload(Png(size));
            using var refused = await client.PostAsync("/v1/files", form);
            await AssertProblemAsync(refused, 413, "payload-too-large");
            Assert.Equal(Limit, (await ReadJsonAsync(refused)).GetProperty("maxBytes").GetInt64());
        }

        var executable = new byte[2048];
        executable[0] = (byte)'M';
        executable[1] = (byte)'Z';
        using (var form = Upload(executable, "renamed.png"))
        {
            await ExpectProblemAsync(client.PostAsync("/v1/files", form), 415, "unsupported-media-type");
        }

        await ExpectProblemAsync(client.PostAsJsonAsync("/v1/files", new { purpose = "avatar" }), 415, "unsupported-media-type");
        using (var form = Upload(Png(10), purpose: "invoice"))
        {
            await ExpectProblemAsync(client.PostAsync("/v1/files", form), 400, "validation-failed");
        }

        using (var form = new MultipartFormDataContent { { new StringContent("avatar"), "purpose" } })
        {
            await ExpectProblemAsync(client.PostAsync("/v1/files", form), 400, "validation-failed");
        }
    }

    [Fact]
    [Trait("Scenario", "BE-T-055")]
    public async Task Upload_WithAnIdempotencyKey_TakesMoreThanOneMegabyte_AndKeepsTheFileLimit()
    {
        using var client = await AsAsync(AshaId);
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
        using var form = Upload(Png(1536 * 1024));
        var bytes = await form.ReadAsByteArrayAsync();
        async Task<HttpResponseMessage> Send()
        {
            using var content = new ByteArrayContent(bytes);
            content.Headers.ContentType = form.Headers.ContentType;
            return await client.PostAsync("/v1/files", content);
        }

        var first = await ExpectAsync(Send(), HttpStatusCode.Created);
        var second = await ExpectAsync(Send(), HttpStatusCode.Created);

        Assert.Equal(first.GetProperty("id").GetGuid(), second.GetProperty("id").GetGuid());
        using var large = Upload(Png(3 * 1024 * 1024));
        // Its own key: label designs let a 3 MB body reach the key check, which would answer the used key before the file limit.
        client.DefaultRequestHeaders.Remove("Idempotency-Key");
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString());
        await ExpectProblemAsync(client.PostAsync("/v1/files", large), 413, "payload-too-large");
    }

    [Fact]
    [Trait("Scenario", "BE-T-055")]
    public async Task CompanyLogo_IsForTheSuperAdminAndTheCompanyAdmin()
    {
        using var admin = await AsAsync(AshaId);
        using var staff = await AsAsync(BharatId);
        using var platform = await AsAsync(SuperAdminId);
        using (var form = Upload(Png(100), purpose: "company-logo"))
        {
            await ExpectProblemAsync(staff.PostAsync("/v1/files", form), 403, "forbidden");
        }

        // The Company Admin uploads the company's own logo (WB-1.3.1, TS-012 step 2).
        using (var form = Upload(Png(100), purpose: "company-logo"))
        {
            await ExpectAsync(admin.PostAsync("/v1/files", form), HttpStatusCode.Created);
        }

        using var logo = Upload(Png(100), purpose: "company-logo");
        var created = await ExpectAsync(platform.PostAsync("/v1/files", logo), HttpStatusCode.Created);
        using (var download = await platform.GetAsync($"/v1/files/{created.GetProperty("id").GetGuid()}"))
        {
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        }

        // A platform file is readable by a company only while it is that company's logo (WB-1.1.4).
        await ExpectProblemAsync(admin.GetAsync($"/v1/files/{created.GetProperty("id").GetGuid()}"), 404, "not-found");
    }

    [Fact]
    [Trait("Scenario", "BE-T-056")]
    public async Task FilesOfAnotherCompany_AreNotFound()
    {
        using var other = await AsAsync(ChitraId);
        var foreign = await UploadAsync(other);
        using var admin = await AsAsync(AshaId);
        using var platform = await AsAsync(SuperAdminId);

        await ExpectProblemAsync(admin.GetAsync($"/v1/files/{foreign}"), 404, "not-found");
        await ExpectProblemAsync(platform.GetAsync($"/v1/files/{foreign}"), 404, "not-found");
        await ExpectProblemAsync(admin.GetAsync($"/v1/files/{Guid.NewGuid()}"), 404, "not-found");
        var version = (await UserRowAsync(AshaId)).Version;
        await ExpectProblemAsync(admin.PatchAsJsonAsync("/v1/me", new { photoFileId = foreign, version }), 400, "validation-failed");
        Assert.Null((await UserRowAsync(AshaId)).PhotoFileId);
        var trail = await ExpectAsync(admin.GetAsync($"/v1/audit-log?entityId={foreign}"), HttpStatusCode.OK);
        Assert.Equal(0, trail.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    [Trait("Scenario", "BE-T-057")]
    public async Task PatchMe_ChangesNameAndPhoto_IsAudited_AndCannotChangeTheEmail()
    {
        using var client = await AsAsync(AshaId);
        var photo = await UploadAsync(client);
        var me = await ExpectAsync(client.GetAsync("/v1/me"), HttpStatusCode.OK);
        Assert.Equal(EmailA, me.GetProperty("email").GetString());
        Assert.Equal("company_admin", me.GetProperty("roleKind").GetString());
        Assert.Equal("Alpha Foods", me.GetProperty("company").GetProperty("name").GetString());
        var version = me.GetProperty("version").GetInt64();

        var updated = await ExpectAsync(
            client.PatchAsJsonAsync("/v1/me", new { fullName = " Asha Rao ", photoFileId = photo, email = "other@example.test", mobile = "9800000099", version }),
            HttpStatusCode.OK);

        Assert.Equal("Asha Rao", updated.GetProperty("fullName").GetString());
        Assert.Equal(photo, updated.GetProperty("photoFileId").GetGuid());
        Assert.Equal(EmailA, updated.GetProperty("email").GetString());
        Assert.Equal(MobileA, updated.GetProperty("mobile").GetString());
        var entry = Assert.Single(await AuditRowsAsync(), a => a.EntityId == AshaId && a.Action == "update" && a.ActorUserId == AshaId);
        var changes = JsonElement.Parse(entry.Changes!);
        Assert.Equal(["fullName", "photoFileId"], changes.EnumerateObject().Select(p => p.Name).Order());
        await ExpectProblemAsync(client.PatchAsJsonAsync("/v1/me", new { fullName = "Stale", version }), 409, "conflict-version");

        // A field left out stays; an explicit null removes the photo.
        version = updated.GetProperty("version").GetInt64();
        var renamed = await ExpectAsync(client.PatchAsJsonAsync("/v1/me", new { fullName = "Asha", version }), HttpStatusCode.OK);
        Assert.Equal(photo, renamed.GetProperty("photoFileId").GetGuid());
        version = renamed.GetProperty("version").GetInt64();
        var cleared = await ExpectAsync(client.PatchAsJsonAsync("/v1/me", new { photoFileId = (Guid?)null, version }), HttpStatusCode.OK);
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("photoFileId").ValueKind);
        Assert.Equal("Asha", cleared.GetProperty("fullName").GetString());
    }

    [Fact]
    [Trait("Scenario", "BE-009")]
    public async Task AnonymousEndpoint_CalledWithABearerToken_DoesNotCountAsActivity()
    {
        var session = await SignInAsync(EmailA);
        var start = (await SessionRowAsync(session.SessionId)).LastActivityAt;
        Advance(TimeSpan.FromMinutes(20));
        var fresh = await WithFreshAccessTokenAsync(session, AshaId);

        using (var health = await SendAsAsync(fresh, HttpMethod.Get, "/health"))
        {
            Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        }

        Assert.Equal(start, (await SessionRowAsync(session.SessionId)).LastActivityAt);
        using (var me = await SendAsAsync(fresh, HttpMethod.Get, "/v1/me"))
        {
            Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        }

        Assert.True((await SessionRowAsync(session.SessionId)).LastActivityAt > start);
        Advance(TimeSpan.FromMinutes(31));
        fresh = await WithFreshAccessTokenAsync(session, AshaId);
        using var idle = await SendAsAsync(fresh, HttpMethod.Get, "/v1/me");
        await AssertProblemAsync(idle, 401, AuthProblemCodes.SessionExpired);
    }
}
