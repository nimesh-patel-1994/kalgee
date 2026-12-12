using System.Net;
using System.Net.Http.Json;

using Kalgee.Application.Files;
using Kalgee.Infrastructure.Jobs;
using Kalgee.IntegrationTests.Products;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.Platform;

/// <summary>The PH-1 gate shortcuts (BE-070): the upload limit of one user and the clean-up of files nothing refers to.</summary>
[Trait("Batch", "WB-1.4.4")]
public sealed class PhaseGateTests : ProductTestBase
{
    public PhaseGateTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-165")]
    public async Task TheThirtyFirstUploadOfAUserInAMinute_IsRefusedWithRetryAfter()
    {
        var admin = await AsAsync(AshaId);
        for (var i = 0; i < 30; i++)
        {
            await UploadAsync(admin);
        }

        using var form = Upload(Png(64));
        using var refused = await admin.PostAsync(Files, form);

        await AssertProblemAsync(refused, 429, "rate-limited");
        Assert.InRange(refused.Headers.RetryAfter!.Delta!.Value, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1));
        // The limit is the user's own, not the company's or the address's.
        await UploadAsync(await AsAsync(ChitraId));
    }

    [Fact]
    [Trait("Scenario", "BE-T-165")]
    public async Task TheDailyCleanUp_RemovesOnlyUnreferencedFilesOlderThanADay_WithTheirContent()
    {
        var admin = await AsAsync(AshaId);
        var orphanImage = await UploadImageAsync(admin, TestImages.Noise(200, 200));
        var productImage = await UploadImageAsync(admin, TestImages.Noise(200, 200));
        var photo = await UploadAsync(admin);
        var logo = await UploadAsync(admin, "company-logo");
        var design = await UploadAsync(admin, "label-design");
        await ReferToAsync(admin, productImage, photo, logo, design);
        var oldKeys = await KeysAsync(orphanImage);

        Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddHours(24);
        var young = await UploadAsync(await AsAsync(AshaId));
        Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddHours(1);
        await RunCleanUpAsync();

        Assert.Equal("0", await ScalarAsync($"select count(*)::text from files where id = '{orphanImage}'"));
        Assert.All(oldKeys, key => Assert.False(File.Exists(PathOf(key)), key));
        foreach (var kept in new[] { productImage, photo, logo, design, young })
        {
            Assert.Equal("1", await ScalarAsync($"select count(*)::text from files where id = '{kept}'"));
            Assert.All(await KeysAsync(kept), key => Assert.True(File.Exists(PathOf(key)), key));
        }

        Assert.Equal("true", await ScalarAsync($"select succeeded::text from job_runs where job = '{OrphanFileCleanupJob.JobName}'"));
    }

    private static async Task<Guid> UploadAsync(HttpClient client, string purpose)
    {
        using var form = Upload(Png(64), "file.png", purpose);
        return IdOf(await ExpectAsync(client.PostAsync(Files, form), HttpStatusCode.Created));
    }

    private static async Task ReferToAsync(HttpClient admin, Guid productImage, Guid photo, Guid logo, Guid design)
    {
        var unit = await UnitAsync(admin);
        await SetDefaultsAsync(admin, 6);
        var product = await CreateProductAsync(admin, Body(unit, await CategoryAsync(admin)));
        await ExpectAsync(
            admin.PutAsJsonAsync($"{Products}/{IdOf(product)}/images", new { fileIds = new[] { productImage }, version = VersionOf(product) }), HttpStatusCode.OK);
        var me = await ExpectAsync(admin.GetAsync("/v1/me"), HttpStatusCode.OK);
        await ExpectAsync(admin.PatchAsJsonAsync("/v1/me", new { photoFileId = photo, version = VersionOf(me) }), HttpStatusCode.OK);
        var profile = await ExpectAsync(admin.GetAsync("/v1/company/profile"), HttpStatusCode.OK);
        await ExpectAsync(admin.PatchAsJsonAsync("/v1/company/profile", new { logoFileId = logo, version = VersionOf(profile) }), HttpStatusCode.OK);
        await CreateAsync(admin, "/v1/labels", new { name = "Front label", productId = IdOf(product), size = "500 g", language = "English", unitId = unit, designFileId = design });
    }

    /// <summary>The storage keys of a file: the original and, for a product image, its two renditions.</summary>
    private async Task<IReadOnlyList<string>> KeysAsync(Guid fileId)
    {
        var key = await ScalarAsync($"select storage_key from files where id = '{fileId}'");
        var renditions = await ScalarAsync($"select has_renditions::text from files where id = '{fileId}'");
        return renditions == "true" ? [key, .. ImageRenditionService.RenditionKeys(key)] : [key];
    }

    private string PathOf(string key) => Path.Combine(Factory.StorageRoot, key);

    private async Task RunCleanUpAsync() =>
        Assert.True(await Factory.Services.GetRequiredService<JobRunner>().RunAsync(OrphanFileCleanupJob.JobName, CancellationToken.None));
}
