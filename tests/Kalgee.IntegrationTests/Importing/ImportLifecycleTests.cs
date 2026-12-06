using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Application.Imports;
using Kalgee.Infrastructure.Imports;
using Kalgee.Infrastructure.Jobs;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using Npgsql;

namespace Kalgee.IntegrationTests.Importing;

/// <summary>The life of an import job and its removal (TS-015 steps 2 to 7 and 9). Test data only.</summary>
[Trait("Batch", "WB-1.3.3")]
public sealed class ImportLifecycleTests : ImportTestBase
{
    private const string SupplierHeader = "name,gstin,stateCode";

    public ImportLifecycleTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-147")]
    public async Task APreviewIsFixedAndRevalidated_AndConfirmSkipsWhatIsStillInvalid()
    {
        var admin = await AsAsync(AshaId);
        var job = await UploadFileAsync(admin, "suppliers", SupplierHeader, "First,,24", ",,24", "Third,,", "Fourth,,55");
        Assert.Equal(("previewed", (4, 1, 3)), (Status(job), Counts(job)));
        var invalid = await RowsAsync(admin, job, "invalid");
        Assert.Equal([("required", "name")], ErrorsOf(invalid[0]));

        var url = $"{Jobs}/{IdOf(job)}/rows/{IdOf(invalid[0])}";
        await ExpectProblemAsync(admin.PatchAsJsonAsync(url, new { version = VersionOf(invalid[0]), values = new { colour = "red" } }), 400, "validation-failed");
        var stillWrong = await ExpectAsync(
            admin.PatchAsJsonAsync(url, new { version = VersionOf(invalid[0]), values = new { name = "first" } }), HttpStatusCode.OK);
        Assert.Equal([("duplicate-in-file", (string?)null)], ErrorsOf(stillWrong));
        await ExpectProblemAsync(admin.PatchAsJsonAsync(url, new { version = VersionOf(invalid[0]), values = new { name = "Second" } }), 409, "conflict-version");
        var fixedRow = await ExpectAsync(
            admin.PatchAsJsonAsync(url, new { version = VersionOf(stillWrong), values = new { name = "Second" } }), HttpStatusCode.OK);
        Assert.Equal(("valid", "create"), (Str(fixedRow, "status"), Str(fixedRow, "action")));
        var afterFix = await JobAsync(admin, IdOf(job));
        Assert.Equal((4, 2, 2), Counts(afterFix));
        Assert.True(VersionOf(afterFix) != VersionOf(job));
        // The preview the caller saw is gone.
        await ExpectProblemAsync(ConfirmAsync(admin, job), 409, "conflict-version");

        await ExpectAsync(admin.PostAsync($"{Jobs}/{IdOf(job)}/revalidate", null), HttpStatusCode.Accepted);
        var revalidated = await JobAsync(admin, IdOf(job));
        Assert.Equal(("previewed", (4, 2, 2)), (Status(revalidated), Counts(revalidated)));
        Assert.Empty(await ItemsAsync(admin, "/v1/suppliers"));

        var done = await ImportAsync(admin, revalidated);

        Assert.Equal(("completed", (2, 0, 0)), (Status(done), Results(done)));
        Assert.Equal(("Asha Admin", "Asha Admin"), (Str(done, "createdByName"), Str(done, "confirmedByName")));
        Assert.Equal(2, (await RowsAsync(admin, done, "skipped")).Count);
        Assert.Equal(["First", "Second"], (await ItemsAsync(admin, "/v1/suppliers")).Select(s => Str(s, "name")));
        await ExpectProblemAsync(admin.PostAsync($"{Jobs}/{IdOf(job)}/revalidate", null), 409, "import-not-editable");
        await ExpectProblemAsync(admin.PatchAsJsonAsync(url, new { version = VersionOf(fixedRow), values = new { name = "Late" } }), 409, "import-not-editable");
        // The same file again is pointed out.
        var again = await UploadFileAsync(admin, "suppliers", SupplierHeader, "First,,24", ",,24", "Third,,", "Fourth,,55");
        Assert.Equal(IdOf(job), again.GetProperty("duplicateOfJobId").GetGuid());
    }

    [Fact]
    [Trait("Scenario", "BE-T-147")]
    public async Task DataChangedSinceThePreview_SendsTheJobBack_AndImportsNothing()
    {
        var admin = await AsAsync(AshaId);
        var job = await UploadFileAsync(admin, "suppliers", SupplierHeader, "Alpha,,24", $"Beta,{TestCompanies.Gstin("27", "SUPPL0001A")},");
        await CreateAsync(admin, "/v1/suppliers", new { name = "Beta", stateCode = "24" });

        var back = await ImportAsync(admin, job);

        Assert.Equal(("previewed", "rows-changed", (2, 1, 1)), (Status(back), Str(back, "errorCode"), Counts(back)));
        Assert.Equal(0, back.GetProperty("importedRows").GetInt32());
        Assert.Null(Str(back, "confirmedByName"));
        Assert.Equal([("supplier-name-taken", "name")], ErrorsOf(Assert.Single(await RowsAsync(admin, back, "invalid"))));
        Assert.Equal(["Beta"], (await ItemsAsync(admin, "/v1/suppliers")).Select(s => Str(s, "name")));

        var done = await ImportAsync(admin, back);
        Assert.Equal(("completed", null, (1, 0, 0)), (Status(done), Str(done, "errorCode"), Results(done)));
    }

    [Fact]
    [Trait("Scenario", "BE-T-147")]
    public async Task AJobLeftRunning_IsTakenUpAtTheNextStart()
    {
        var admin = await AsAsync(AshaId);
        Factory.Imports.Held = true;
        var job = await UploadFileAsync(admin, "brands", "name", "Sample Brand");
        Assert.Equal("validating", Status(job));
        Assert.Equal("pending", Str(Assert.Single(await RowsAsync(admin, job)), "status"));
        await ExpectProblemAsync(ConfirmAsync(admin, job), 422, "import-not-ready");

        await RunNewWorkerAsync(admin, job, "previewed");
        var preview = await JobAsync(admin, IdOf(job));
        await ExpectAsync(ConfirmAsync(admin, preview), HttpStatusCode.Accepted);
        Assert.Equal("confirming", Status(await JobAsync(admin, IdOf(job))));
        await RunNewWorkerAsync(admin, job, "completed");
        // A step that is run again does nothing.
        await Factory.Services.GetRequiredService<ImportRunner>().RunAsync(IdOf(job), CancellationToken.None);

        Assert.Single(await ItemsAsync(admin, "/v1/brands"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-147")]
    public async Task ChangingOrRemovingAConversion_NeedsTheRightToDeleteUnits()
    {
        const string header = "code,name,decimals,convertsTo,factor";
        var admin = await AsAsync(AshaId);
        await ImportAsync(admin, await UploadFileAsync(admin, "units", header, "pcs,Pieces,0,,", "box,Box,0,pcs,12", "bag,Bag,0,pcs,5"));
        var editor = await AsAsync(await AddStaffAsync(CompanyA, "Edit Only", await AddRoleAsync(CompanyA, "Unit Editor", "units:create", "units:edit")));

        // A change and a removal are refused; a rename and a new conversion are not.
        var job = await UploadFileAsync(editor, "units", header, "box,Box,0,pcs,10", "bag,Bag,0,,", "pcs,Piece,0,,", "set,Set,0,pcs,2");
        Assert.Equal((4, 2, 2), Counts(job));
        var refused = await RowsAsync(editor, job, "invalid");
        Assert.All(refused, row => Assert.Equal([("forbidden", "convertsTo")], ErrorsOf(row)));
        var fixedRow = await ExpectAsync(
            editor.PatchAsJsonAsync($"{Jobs}/{IdOf(job)}/rows/{IdOf(refused[0])}", new { version = VersionOf(refused[0]), values = new { factor = "11" } }),
            HttpStatusCode.OK);
        Assert.Equal([("forbidden", "convertsTo")], ErrorsOf(fixedRow));

        // The rights of the confirmer count: a preview made with the right is sent back.
        var allowed = await UploadFileAsync(admin, "units", header, "box,Box,0,pcs,10");
        Assert.Equal((1, 1, 0), Counts(allowed));
        var back = await ImportAsync(editor, allowed);
        Assert.Equal(("previewed", "rows-changed", (1, 0, 1)), (Status(back), Str(back, "errorCode"), Counts(back)));
        var box = (await ItemsAsync(admin, "/v1/units")).Single(u => Str(u, "code") == "box");
        Assert.Equal(12m, box.GetProperty("conversion").GetProperty("factor").GetDecimal());
    }

    [Theory]
    [Trait("Scenario", "BE-T-147")]
    [InlineData("confirm")]
    [InlineData("revalidate")]
    public async Task ConfirmAndRevalidate_WaitForTheLockOfTheJob(string operation)
    {
        var admin = await AsAsync(AshaId);
        var job = await UploadFileAsync(admin, "brands", "name", "Sample Brand");
        // The lock as a row fix in progress holds it.
        var held = await LockJobAsync(job);

        var request = operation == "confirm" ? ConfirmAsync(admin, job) : admin.PostAsync($"{Jobs}/{IdOf(job)}/revalidate", null);
        await UntilALockIsWaitedForAsync();
        Assert.False(request.IsCompleted);
        Assert.Equal("previewed", Status(await JobAsync(admin, IdOf(job))));
        await held.DisposeAsync();

        await ExpectAsync(request, HttpStatusCode.Accepted);
        Assert.Equal(operation == "confirm" ? "completed" : "previewed", Status(await JobAsync(admin, IdOf(job))));
    }

    [Fact]
    [Trait("Scenario", "BE-T-147")]
    public async Task ConfirmAndFixOfAJobBeingValidated_AreRefused_WithoutWaitingForItsLock()
    {
        var admin = await AsAsync(AshaId);
        Factory.Imports.Held = true;
        var job = await UploadFileAsync(admin, "brands", "name", "Sample Brand");
        var row = Assert.Single(await RowsAsync(admin, job));
        // The lock as the running validation holds it; it is not released before the answers.
        await using var held = await LockJobAsync(job);
        var limit = TimeSpan.FromSeconds(10);

        await ExpectProblemAsync(ConfirmAsync(admin, job).WaitAsync(limit), 422, "import-not-ready");
        await ExpectProblemAsync(
            admin.PatchAsJsonAsync($"{Jobs}/{IdOf(job)}/rows/{IdOf(row)}", new { version = VersionOf(row), values = new { name = "Early" } }).WaitAsync(limit),
            409, "import-not-editable");
    }

    [Fact]
    [Trait("Scenario", "BE-T-147")]
    public async Task AFixOfAJobThatLeftThePreviewMeanwhile_IsRefused()
    {
        var admin = await AsAsync(AshaId);
        var job = await UploadFileAsync(admin, "brands", "name", "Sample Brand");
        var row = Assert.Single(await RowsAsync(admin, job));
        // Stops the fix between its first and its second read of the job.
        var held = await LockAsync("begin; lock table brands in access exclusive mode");

        var request = admin.PatchAsJsonAsync($"{Jobs}/{IdOf(job)}/rows/{IdOf(row)}", new { version = VersionOf(row), values = new { name = "Late" } });
        await UntilALockIsWaitedForAsync();
        await ExecuteSqlAsync($"update import_jobs set status = 'confirming' where id = '{IdOf(job)}'");
        await held.DisposeAsync();

        await ExpectProblemAsync(request, 409, "import-not-editable");
        Assert.Equal("Sample Brand", Str((await RowsAsync(admin, job))[0].GetProperty("values"), "name"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-147")]
    public async Task AJobLockedWhenTheWorkerTakesIt_IsQueuedAgain()
    {
        var admin = await AsAsync(AshaId);
        Factory.Imports.Held = true;
        var job = await UploadFileAsync(admin, "brands", "name", "Sample Brand");
        var held = await LockJobAsync(job);
        var release = Task.Run(async () =>
        {
            // Long enough for the new worker to have found the job locked.
            await Task.Delay(TimeSpan.FromSeconds(2));
            var before = Status(await JobAsync(admin, IdOf(job)));
            await held.DisposeAsync();
            return before;
        });

        await RunNewWorkerAsync(admin, job, "previewed");

        Assert.Equal("validating", await release);
    }

    [Fact]
    [Trait("Scenario", "BE-T-147")]
    public async Task JobsBelongToTheirCompany_AndNeedTheRightsOfTheEntity()
    {
        var admin = await AsAsync(AshaId);
        var job = await UploadFileAsync(admin, "brands", "name", "Sample Brand", "Other Brand");
        var row = (await RowsAsync(admin, job))[0];

        var other = await AsAsync(ChitraId);
        var url = $"{Jobs}/{IdOf(job)}";
        await ExpectProblemAsync(other.GetAsync(url), 404, "not-found");
        await ExpectProblemAsync(other.GetAsync(url + "/rows"), 404, "not-found");
        await ExpectProblemAsync(other.PatchAsJsonAsync($"{url}/rows/{IdOf(row)}", new { version = VersionOf(row), values = new { name = "Taken" } }), 404, "not-found");
        await ExpectProblemAsync(other.PostAsync(url + "/revalidate", null), 404, "not-found");
        await ExpectProblemAsync(ConfirmAsync(other, job), 404, "not-found");

        var viewer = await AsAsync(await AddStaffAsync(CompanyA, "View Only", await AddRoleAsync(CompanyA, "Viewer", "brands:view", "suppliers:create")));
        await ExpectProblemAsync(SendFileAsync(viewer, "brands", Csv("name", "X")), 403, "forbidden");
        await ExpectProblemAsync(viewer.GetAsync("/v1/imports/brands/template"), 403, "forbidden");
        await ExpectProblemAsync(viewer.GetAsync(url), 403, "forbidden");
        await ExpectProblemAsync(ConfirmAsync(viewer, job), 403, "forbidden");

        // Create without edit imports new records, not changes of existing ones.
        await CreateAsync(admin, "/v1/brands", new { name = "other brand" });
        await ExpectAsync(admin.PostAsync(url + "/revalidate", null), HttpStatusCode.Accepted);
        var changing = await JobAsync(admin, IdOf(job));
        var creatorRole = await AddRoleAsync(CompanyA, "Creator", "brands:create");
        var creatorId = await AddStaffAsync(CompanyA, "Only Create", creatorRole);
        var creator = await AsAsync(creatorId);
        await ExpectProblemAsync(ConfirmAsync(creator, changing), 403, "forbidden");

        // The rights are those at the time of the work, not of the request.
        var own = await UploadFileAsync(creator, "brands", "name", "Third Brand");
        Factory.Imports.Held = true;
        await ExpectAsync(ConfirmAsync(creator, own), HttpStatusCode.Accepted);
        await ExecuteSqlAsync($"delete from user_roles where user_id = '{creatorId}'");
        await ExecuteSqlAsync($"update companies set permissions_version = permissions_version + 1 where id = '{CompanyA}'");
        await Factory.Services.GetRequiredService<ImportRunner>().RunAsync(IdOf(own), CancellationToken.None);

        var failed = await JobAsync(admin, IdOf(own));
        Assert.Equal(("failed", "forbidden"), (Status(failed), Str(failed, "errorCode")));
        Assert.Equal(["other brand"], (await ItemsAsync(admin, "/v1/brands")).Select(b => Str(b, "name")));
    }

    [Fact]
    [Trait("Scenario", "BE-T-147")]
    public async Task UploadsThatCannotBecomeAJob_AreRefused()
    {
        var admin = await AsAsync(AshaId);

        await ExpectProblemAsync(SendFileAsync(admin, "brands", new byte[ImportLimits.MaxFileBytes + 1]), 413, "payload-too-large");
        await ExpectProblemAsync(SendFileAsync(admin, "brands", Csv("name", "A"), "brands.xlsx"), 415, "unsupported-media-type");
        await ExpectProblemAsync(SendFileAsync(admin, "brands", Csv("title", "A")), 422, "template-mismatch");
        await ExpectProblemAsync(SendFileAsync(admin, "brands", Csv("name")), 422, "import-empty");
        await ExpectProblemAsync(SendFileAsync(admin, "orders", Csv("name", "A")), 404, "not-found"); // products became an entity in WB-1.4.1
        var empty = await UploadFileAsync(admin, "brands", "name", new string('a', 1001));
        await ExpectProblemAsync(ConfirmAsync(admin, empty), 422, "import-has-no-valid-rows");
        Assert.Equal("1", await ScalarAsync("select count(*)::text from import_jobs"));

        using var template = await admin.GetAsync("/v1/imports/brands/template?format=csv");
        Assert.Equal(HttpStatusCode.OK, template.StatusCode);
        Assert.Equal("brands-template.csv", template.Content.Headers.ContentDisposition!.FileName!.Trim('"'));
        await ExpectProblemAsync(admin.GetAsync("/v1/imports/brands/template?format=pdf"), 400, "validation-failed");
    }

    [Fact]
    [Trait("Scenario", "BE-T-149")]
    public async Task JobsOlderThanThirtyDays_AreRemovedWithTheirRows_ByOneRunAtATime()
    {
        var start = Factory.Clock.UtcNow;
        var old = await UploadFileAsync(await AsAsync(AshaId), "brands", "name", "Old Brand");
        Factory.Clock.UtcNow = start + TimeSpan.FromDays(2);
        var young = await UploadFileAsync(await AsAsync(ChitraId), "brands", "name", "Young Brand");
        Factory.Clock.UtcNow = start + TimeSpan.FromDays(31);
        var runner = Factory.Services.GetRequiredService<JobRunner>();

        // Not pooled: closing the connection ends its session, which releases the lock of the "other instance".
        await using (var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(Factory.ConnectionString) { Pooling = false }.ToString()))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("select pg_advisory_lock(hashtextextended(@name, 0))", connection);
            command.Parameters.AddWithValue("name", JobRunner.LockName(ImportCleanupJob.JobName));
            await command.ExecuteNonQueryAsync();

            Assert.False(await runner.RunAsync(ImportCleanupJob.JobName, CancellationToken.None));
        }

        Assert.True(await runner.RunAsync(ImportCleanupJob.JobName, CancellationToken.None));

        Assert.Equal(IdOf(young).ToString(), await ScalarAsync("select string_agg(id::text, ',') from import_jobs"));
        Assert.Equal("0", await ScalarAsync($"select count(*)::text from import_rows where import_job_id = '{IdOf(old)}'"));
        Assert.Equal("1", await ScalarAsync("select count(*)::text from import_rows"));
        Assert.Equal("1", await ScalarAsync("select count(*)::text from job_runs where job = 'import-cleanup' and succeeded"));
    }

    private Task<NpgsqlConnection> LockJobAsync(JsonElement job) =>
        LockAsync($"select pg_advisory_lock(hashtextextended('kalgee:import:{IdOf(job)}', 0))");

    /// <summary>Takes a lock in a session of its own; disposing the connection ends the session and so the lock.</summary>
    private async Task<NpgsqlConnection> LockAsync(string sql)
    {
        var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(Factory.ConnectionString) { Pooling = false }.ToString());
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
        return connection;
    }

    private async Task UntilALockIsWaitedForAsync()
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (await ScalarAsync("select count(*)::text from pg_locks where not granted") == "0")
        {
            Assert.True(DateTime.UtcNow < deadline, "Nothing waited for a lock.");
            await Task.Delay(50);
        }
    }

    private async Task ExecuteSqlAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(Factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>A worker as a new process starts it, with an empty queue; it finds the job in the database.</summary>
    private async Task RunNewWorkerAsync(HttpClient client, JsonElement job, string status)
    {
        using var worker = new ImportWorker(
            Factory.Services.GetRequiredService<ImportRunner>(), new ChannelImportDispatcher(), NullLogger<ImportWorker>.Instance);
        await worker.StartAsync(CancellationToken.None);
        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (Status(await JobAsync(client, IdOf(job))) != status)
            {
                Assert.True(DateTime.UtcNow < deadline, $"The job did not become {status}.");
                await Task.Delay(100);
            }
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }
}
