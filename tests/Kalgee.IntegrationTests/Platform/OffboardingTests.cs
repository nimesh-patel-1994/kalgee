using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using Kalgee.Application.Platform.Offboarding;
using Kalgee.Domain.Notifications;
using Kalgee.Domain.Usage;
using Kalgee.Infrastructure.Jobs;
using Kalgee.Infrastructure.Offboarding;
using Kalgee.IntegrationTests.Subscriptions;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.Extensions.DependencyInjection;

using Npgsql;

namespace Kalgee.IntegrationTests.Platform;

/// <summary>Company offboarding (TS-011 step 8, AC WB-1.2.3 #4): export, retention, cancel and the deletion.</summary>
[Trait("Batch", "WB-1.2.3")]
public sealed class OffboardingTests : BillingTestBase
{
    private const string Requests = "/v1/platform/offboarding-requests";

    public OffboardingTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    [Fact]
    [Trait("Scenario", "BE-T-089")]
    public async Task ExportCanBeDownloaded_AndNothingIsDeletedUntilTheRetentionDateHasPassed()
    {
        var platform = await AsAsync(SuperAdminId);
        var seeded = await SeedAsync(platform, CompanyA, AshaId);
        var companyAdmin = await AsAsync(AshaId);

        var started = await StartedAsync(platform, CompanyA, retentionDays: 30);

        Assert.Equal("requested", Text(started, "status"));
        Assert.Equal("2026-12-15", Text(started, "retentionUntil"));
        Assert.Equal("suspended", Text(await GetCompanyAsync(platform, CompanyA), "status"));
        Assert.Equal("offboarding", await ScalarAsync($"select source from company_status_history where company_id = '{CompanyA}' order by changed_at desc, id desc limit 1"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await companyAdmin.GetAsync("/v1/me")).StatusCode);
        await ExpectProblemAsync(platform.GetAsync($"{Requests}/{Id(started)}/export"), 422, "export-not-ready");

        await RunAsync(OffboardingExportJob.JobName);

        var listed = (await ExpectAsync(platform.GetAsync(Requests), HttpStatusCode.OK)).GetProperty("items")[0];
        Assert.Equal("exported", Text(listed, "status"));
        Assert.NotEqual(JsonValueKind.Null, listed.GetProperty("exportedAt").ValueKind);
        using (var response = await platform.GetAsync($"{Requests}/{Id(started)}/export"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("application/zip", response.Content.Headers.ContentType?.MediaType);
        }

        var download = Assert.Single(await AuditRowsAsync(), a => a.Action == "offboarding-export-download");
        Assert.Equal(((Guid?)null, (Guid?)SuperAdminId, (Guid?)Id(started)), (download.CompanyId, download.ActorUserId, download.EntityId));

        var before = await RowsOfAsync(CompanyA);
        foreach (var day in new[] { 0, 29, 30 })
        {
            SetDay(day);
            await RunAsync(OffboardingDeletionJob.JobName);
            Assert.False(await PurgeAsync(Id(started)));
        }

        Assert.Equal(before, await RowsOfAsync(CompanyA));
        Assert.All(seeded.FilePaths, p => Assert.True(File.Exists(p)));

        SetDay(31);
        await RunAsync(OffboardingDeletionJob.JobName);

        var later = await AsAsync(SuperAdminId);
        var deleted = (await ExpectAsync(later.GetAsync(Requests), HttpStatusCode.OK)).GetProperty("items")[0];
        Assert.Equal("deleted", Text(deleted, "status"));
        Assert.NotEqual(JsonValueKind.Null, deleted.GetProperty("deletedAt").ValueKind);
        await ExpectProblemAsync(later.GetAsync($"{Requests}/{Id(started)}/export"), 422, "export-not-ready");
        await ExpectProblemAsync(CancelAsync(later, Id(started)), 422, "offboarding-not-open");
        await ExpectProblemAsync(StartAsync(later, CompanyA), 404, "not-found");
    }

    [Fact]
    [Trait("Scenario", "BE-T-133")]
    public async Task Export_HoldsTheCompanyOnly_WithoutHashesOrSecrets_AndNeutralisesFormulas()
    {
        var platform = await AsAsync(SuperAdminId);
        var seeded = await SeedAsync(platform, CompanyA, AshaId);
        await SeedAsync(platform, CompanyB, ChitraId);
        var pushToken = "push-" + Guid.NewGuid().ToString("N");
        await Factory.ExecuteAsOwnerAsync(
            $"update user_sessions set push_token = '{pushToken}', push_provider = 'fcm', refresh_token_hash = decode(md5(id::text), 'hex') where company_id = '{CompanyA}'");
        await Factory.ExecuteAsOwnerAsync(
            $"insert into password_reset_tokens (id, user_id, purpose, token_hash, created_at, expires_at) values (gen_random_uuid(), '{AshaId}', 'reset', decode(md5('reset'), 'hex'), now(), now())");
        var forbidden = await ListAsync($"""
            select password_hash from users where password_hash is not null
            union all select encode(refresh_token_hash, 'hex') from user_sessions where refresh_token_hash is not null
            union all select encode(token_hash, 'hex') from password_reset_tokens
            union all select encode(request_hash, 'hex') from idempotency_keys
            union all select push_token from user_sessions where push_token is not null
            """);
        Assert.True(forbidden.Count >= 5);

        await Factory.ExecuteAsOwnerAsync($"""
            insert into audit_log (id, company_id, occurred_at, actor_role_kind, via_impersonation, entity_type, entity_id, action, changes, ip)
            select gen_random_uuid(), '{CompanyA}', now(), kind, false, 'company', '{CompanyA}', 'update', '[]', address::inet
            from (values ('super_admin', '203.0.113.7'), ('staff', '203.0.113.8')) as v(kind, address)
            """);

        var started = await StartedAsync(platform, CompanyA);
        await RunAsync(OffboardingExportJob.JobName);

        using var zip = new ZipArchive(new MemoryStream(await platform.GetByteArrayAsync($"{Requests}/{Id(started)}/export")));
        var csv = zip.Entries.Where(e => e.Name.EndsWith(".csv", StringComparison.Ordinal)).ToDictionary(e => e.Name, Read);
        Assert.Equal(CompanyExportReader.Tables.Select(t => t.Table + ".csv").Order(), csv.Keys.Order());
        var all = string.Concat(csv.Values);
        Assert.All(forbidden, value => Assert.DoesNotContain(value, all, StringComparison.OrdinalIgnoreCase));
        Assert.All(
            csv.Values.Select(text => text.Split("\r\n")[0]),
            header => Assert.All(
                new[] { "hash", "token", "secret", "cipher", "response_body" },
                word => Assert.DoesNotContain(word, header, StringComparison.OrdinalIgnoreCase)));

        Assert.Contains(CompanyA.ToString(), csv["companies.csv"], StringComparison.Ordinal);
        Assert.Contains(AshaId.ToString(), csv["users.csv"], StringComparison.Ordinal);
        Assert.Contains(seeded.InvoiceId.ToString(), csv["subscription_invoices.csv"], StringComparison.Ordinal);
        Assert.NotEqual(string.Empty, csv["audit_log.csv"].Split("\r\n")[1]);
        Assert.Contains("203.0.113.8", csv["audit_log.csv"], StringComparison.Ordinal);
        Assert.DoesNotContain("203.0.113.7", csv["audit_log.csv"], StringComparison.Ordinal);
        Assert.DoesNotContain(CompanyB.ToString(), all, StringComparison.Ordinal);
        Assert.DoesNotContain(ChitraId.ToString(), csv["users.csv"], StringComparison.Ordinal);

        Assert.Contains("\"'=2+5\"", csv["roles.csv"], StringComparison.Ordinal);
        // No cell starts with the formula; inside the JSON of the audit trail it is text.
        Assert.DoesNotContain(",\"=2+5\"", all, StringComparison.Ordinal);
        Assert.Contains("\"'+919800000000\"", csv["companies.csv"], StringComparison.Ordinal);

        // The uploaded photo and the logo, named by id.
        Assert.Equal(
            seeded.FileIds.Select(f => $"files/{f:N}.png").Order(),
            zip.Entries.Where(e => e.FullName.StartsWith("files/", StringComparison.Ordinal)).Select(e => e.FullName).Order());
    }

    [Fact]
    [Trait("Scenario", "BE-T-133")]
    public async Task Deletion_RemovesTheCompanysRowsAndFiles_KeepsTheBillingRecords_AndTouchesNoOtherCompany()
    {
        var platform = await AsAsync(SuperAdminId);
        var target = await SeedAsync(platform, CompanyA, AshaId);
        var other = await SeedAsync(platform, CompanyB, ChitraId);
        var gstin = Text(await GetCompanyAsync(platform, CompanyA), "gstin");
        var started = await StartedAsync(platform, CompanyA, retentionDays: 30);
        await RunAsync(OffboardingExportJob.JobName);
        var exportPath = ExportPath(Id(started));
        Assert.True(File.Exists(exportPath));
        var otherBefore = await RowsOfAsync(CompanyB);
        const string PlatformEntries = "select id::text from audit_log where company_id is null";
        var platformBefore = await ListAsync(PlatformEntries);
        const string Money = """
            select coalesce(string_agg(t, ',' order by t), '') from (
                select i::text as t from subscription_invoices i union all select p::text from subscription_payments p) x
            """;
        var moneyBefore = await ScalarAsync(Money);
        Assert.NotEmpty(platformBefore);
        // One billing entry that is not the Super Admin's, and one of the company's own that goes.
        await Factory.ExecuteAsOwnerAsync($"""
            insert into audit_log (id, company_id, occurred_at, actor_role_kind, via_impersonation, entity_type, entity_id, action, changes)
            select gen_random_uuid(), '{CompanyA}', now(), 'anonymous', false, kind, gen_random_uuid(), 'update', '[]'
            from (values ('subscriptionPayment'), ('role')) as v(kind)
            """);
        var companyEntries = $"select id::text from audit_log where company_id = '{CompanyA}'";
        var keptEntries = await ListAsync(
            $"{companyEntries} and (actor_role_kind = 'super_admin' or entity_type in ('subscriptionInvoice', 'subscriptionPayment')) order by 1");
        Assert.True((await ListAsync(companyEntries)).Count > keptEntries.Count);
        // The names the deletion relies on are the ones the application writes.
        var written = await ListAsync($"select distinct entity_type from audit_log where company_id = '{CompanyA}'");
        Assert.Contains("subscriptionInvoice", written);
        Assert.Contains("subscriptionPayment", written);

        SetDay(31);
        await RunAsync(OffboardingDeletionJob.JobName);

        foreach (var table in await TenantTablesAsync())
        {
            var left = await ScalarAsync($"select count(*)::text from {table} where company_id = '{CompanyA}'");
            var kept = table switch
            {
                "subscription_invoices" or "subscription_payments" or "offboarding_requests" => "1",
                // The one the invoice refers to.
                "subscriptions" => "1",
                "audit_log" => keptEntries.Count.ToString(CultureInfo.InvariantCulture),
                _ => "0",
            };
            Assert.True(left == kept, $"{table}: {left} rows left, expected {kept}");
        }

        Assert.Equal("0", await ScalarAsync($"select count(*)::text from password_reset_tokens where user_id = '{AshaId}'"));
        Assert.Equal("0", await ScalarAsync($"select count(*)::text from announcement_dismissals where user_id = '{AshaId}'"));
        Assert.Equal(
            $"{gstin}|||100000||||t|t",
            await ScalarAsync($"""
                select concat_ws('|', gstin, address_line1, city, pincode, contact_email, contact_phone, coalesce(logo_file_id::text, ''),
                    purged_at is not null, deleted_at is not null) from companies where id = '{CompanyA}'
                """));
        foreach (var id in target.FileIds)
        {
            Assert.Equal("0", await ScalarAsync($"select count(*)::text from files where id = '{id}'"));
        }

        Assert.All(target.FilePaths, p => Assert.False(File.Exists(p)));
        Assert.False(File.Exists(exportPath));
        Assert.Equal(moneyBefore, await ScalarAsync(Money));
        Assert.Equal(keptEntries, await ListAsync($"{companyEntries} order by 1"));
        Assert.Subset((await ListAsync(PlatformEntries)).ToHashSet(), platformBefore.ToHashSet());
        Assert.Single(await AuditRowsAsync(), a => a.Action == "offboarding-delete" && a.CompanyId == null);
        Assert.Equal(string.Empty, await ScalarAsync($"select coalesce(array_to_string(pending_file_keys, ','), '') from offboarding_requests where id = '{Id(started)}'"));

        Assert.Equal(otherBefore, await RowsOfAsync(CompanyB));
        Assert.All(other.FilePaths, p => Assert.True(File.Exists(p)));
        await ExpectAsync((await AsAsync(ChitraId)).GetAsync("/v1/me"), HttpStatusCode.OK);

        // The number is free again, and the purged row stays out of the way.
        var again = CompanyBody("Returning Company", "ABCDE1234F");
        var purged = await AsAsync(SuperAdminId);
        again["gstin"] = gstin;
        again["pan"] = gstin.Substring(2, 10);
        await ExpectAsync(purged.PostAsJsonAsync(Platform, again), HttpStatusCode.Created);
    }

    [Fact]
    [Trait("Scenario", "BE-T-133")]
    public async Task Deletion_IsOneTransaction_AndAFailedFileRemovalIsTriedAgain()
    {
        var platform = await AsAsync(SuperAdminId);
        var seeded = await SeedAsync(platform, CompanyA, AshaId);
        var started = await StartedAsync(platform, CompanyA, retentionDays: 30);
        await RunAsync(OffboardingExportJob.JobName);
        var before = await RowsOfAsync(CompanyA);
        await Factory.ExecuteAsOwnerAsync("""
            create function refuse() returns trigger language plpgsql as $$ begin raise exception 'refused'; end $$;
            create trigger refuse_files before delete on files for each row execute function refuse();
            """);
        SetDay(31);

        await RunAsync(OffboardingDeletionJob.JobName);

        Assert.Equal(before, await RowsOfAsync(CompanyA));
        Assert.All(seeded.FilePaths, p => Assert.True(File.Exists(p)));
        Assert.False((await JobRunsAsync()).Last().Succeeded);

        // The rows go, and the process stops before the files do.
        await Factory.ExecuteAsOwnerAsync("drop trigger refuse_files on files");
        Assert.True(await PurgeAsync(Id(started)));
        Assert.All(seeded.FilePaths, p => Assert.True(File.Exists(p)));

        await RunAsync(OffboardingDeletionJob.JobName);

        Assert.All(seeded.FilePaths, p => Assert.False(File.Exists(p)));
        Assert.False(File.Exists(ExportPath(Id(started))));
    }

    [Fact]
    [Trait("Scenario", "BE-T-089")]
    public async Task Cancel_StopsTheDeletion_RemovesTheExport_AndAllowsReactivation()
    {
        var platform = await AsAsync(SuperAdminId);
        var started = await StartedAsync(platform, CompanyA, retentionDays: 30);
        await ExpectProblemAsync(StatusAsync(platform, CompanyA, "reactivate"), 422, "invalid-status-transition");
        await ExpectProblemAsync(StartAsync(platform, CompanyA, Text(started, "companyName")), 409, "offboarding-open");
        await RunAsync(OffboardingExportJob.JobName);

        var cancelled = await ExpectAsync(CancelAsync(platform, Id(started)), HttpStatusCode.OK);

        Assert.Equal("cancelled", Text(cancelled, "status"));
        Assert.False(File.Exists(ExportPath(Id(started))));
        await ExpectProblemAsync(platform.GetAsync($"{Requests}/{Id(started)}/export"), 422, "export-not-ready");
        await ExpectProblemAsync(CancelAsync(platform, Id(started)), 422, "offboarding-not-open");
        await ExpectProblemAsync(CancelAsync(platform, Guid.NewGuid()), 404, "not-found");
        Assert.Equal("suspended", Text(await GetCompanyAsync(platform, CompanyA), "status"));

        SetDay(60);
        await RunAsync(OffboardingDeletionJob.JobName);
        await RunAsync(OffboardingExportJob.JobName);
        Assert.False(await PurgeAsync(Id(started)));
        Assert.Equal("1", await ScalarAsync($"select count(*)::text from users where company_id = '{CompanyA}'"));
        var later = await AsAsync(SuperAdminId);
        Assert.Equal("active", Text(await ExpectAsync(StatusAsync(later, CompanyA, "reactivate"), HttpStatusCode.OK), "status"));
    }

    [Fact]
    [Trait("Scenario", "BE-T-089")]
    public async Task FailedExport_BlocksTheDeletion_UntilItIsCancelledAndStartedAgain()
    {
        var platform = await AsAsync(SuperAdminId);
        var seeded = await SeedAsync(platform, CompanyA, AshaId);
        File.Move(seeded.FilePaths[0], seeded.FilePaths[0] + ".away");
        // Suspended before: after the cancellation the company goes back to what its subscription says.
        await ExpectAsync(StatusAsync(platform, CompanyA, "suspend"), HttpStatusCode.OK);
        var started = await StartedAsync(platform, CompanyA, retentionDays: 30);

        await RunAsync(OffboardingExportJob.JobName);

        Assert.Equal("export-failed", Text((await ExpectAsync(platform.GetAsync(Requests), HttpStatusCode.OK)).GetProperty("items")[0], "status"));
        await ExpectProblemAsync(platform.GetAsync($"{Requests}/{Id(started)}/export"), 422, "export-not-ready");
        SetDay(31);
        await RunAsync(OffboardingDeletionJob.JobName);
        Assert.False(await PurgeAsync(Id(started)));
        Assert.Equal("2", await ScalarAsync($"select count(*)::text from users where company_id = '{CompanyA}'"));

        var later = await AsAsync(SuperAdminId);
        await ExpectProblemAsync(StartAsync(later, CompanyA, Text(started, "companyName")), 409, "offboarding-open");
        await ExpectAsync(CancelAsync(later, Id(started)), HttpStatusCode.OK);
        File.Move(seeded.FilePaths[0] + ".away", seeded.FilePaths[0]);
        var second = await StartedAsync(later, CompanyA, retentionDays: 30);
        await RunAsync(OffboardingExportJob.JobName);
        await ExpectAsync(CancelAsync(later, Id(second)), HttpStatusCode.OK);
        await ExpectAsync(StatusAsync(later, CompanyA, "reactivate"), HttpStatusCode.OK);
    }

    [Fact]
    [Trait("Scenario", "BE-T-133")]
    public async Task Start_ChecksTheNameAndTheCaller_AndTakesTheRetentionFromTheSettings()
    {
        var platform = await AsAsync(SuperAdminId);
        var name = Text(await GetCompanyAsync(platform, CompanyA), "name");

        await ExpectProblemAsync(StartAsync(platform, CompanyA, name.ToUpperInvariant()), 422, "name-mismatch");
        await ExpectProblemAsync(StartAsync(platform, CompanyA, name + " "), 422, "name-mismatch");
        await ExpectProblemAsync(StartAsync(platform, CompanyA, name, retentionDays: 29), 400, "validation-failed");
        await ExpectProblemAsync(StartAsync(platform, Guid.NewGuid(), name), 404, "not-found");
        await ExpectProblemAsync(StartAsync(await AsAsync(AshaId), CompanyA, name), 403, "forbidden");
        var (actingAs, _) = await LoginAsAsync(platform, CompanyA);
        await ExpectProblemAsync(StartAsync(actingAs, CompanyA, name), 403, "forbidden");
        await ExpectProblemAsync(actingAs.GetAsync(Requests), 403, "forbidden");
        Assert.Equal("0", await ScalarAsync("select count(*)::text from offboarding_requests"));

        var first = await ExpectAsync(StartAsync(platform, CompanyA, name), HttpStatusCode.Created);
        // 90 days without a saved setting.
        Assert.Equal("2027-02-13", Text(first, "retentionUntil"));
        var settings = await ExpectAsync(platform.GetAsync(Settings), HttpStatusCode.OK);
        await ExpectAsync(
            platform.PutAsJsonAsync(Settings, new { retentionDays = 45, version = settings.GetProperty("version").GetInt64() }), HttpStatusCode.OK);
        // A soft-deleted company is offboarded too.
        Assert.Equal(HttpStatusCode.NoContent, (await platform.DeleteAsync($"{Platform}/{CompanyB}")).StatusCode);
        var second = await StartedAsync(platform, CompanyB);
        Assert.Equal("2026-12-30", Text(second, "retentionUntil"));
    }

    private static Guid Id(JsonElement element) => element.GetProperty("id").GetGuid();

    private static string Read(ZipArchiveEntry entry)
    {
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static Task<HttpResponseMessage> CancelAsync(HttpClient platform, Guid requestId) =>
        platform.PostAsync($"{Requests}/{requestId}/cancel", null);

    private static Task<HttpResponseMessage> StartAsync(HttpClient client, Guid companyId, string name = "Any name", int? retentionDays = null) =>
        client.PostAsJsonAsync($"{Platform}/{companyId}/offboarding", new { confirmName = name, reason = "The customer is leaving", retentionDays });

    private static async Task<JsonElement> StartedAsync(HttpClient platform, Guid companyId, int? retentionDays = null)
    {
        var name = Text(await GetCompanyAsync(platform, companyId), "name");
        return await ExpectAsync(StartAsync(platform, companyId, name, retentionDays), HttpStatusCode.Created);
    }

    private string ExportPath(Guid requestId) => Path.Combine(Factory.StorageRoot, "offboarding", $"{requestId:N}.zip");

    private async Task RunAsync(string job) =>
        Assert.True(await Factory.Services.GetRequiredService<JobRunner>().RunAsync(job, CancellationToken.None));

    /// <summary>The purge itself, asked as the job would on the clock's day.</summary>
    private Task<bool> PurgeAsync(Guid requestId) => InScopeAsync(services => services.GetRequiredService<ICompanyPurger>().PurgeAsync(
        requestId,
        DateOnly.FromDateTime(Factory.Clock.UtcNow.ToOffset(TimeSpan.FromHours(5.5)).DateTime),
        Factory.Clock.UtcNow,
        CancellationToken.None));

    /// <summary>Rows in most tenant tables, a logo, a photo, an invoice that is paid, and a dismissed announcement.</summary>
    private async Task<Seeded> SeedAsync(HttpClient platform, Guid companyId, Guid adminId)
    {
        using var logoForm = Upload(Png(512), "logo.png", "company-logo");
        var logoId = Id(await ExpectAsync(platform.PostAsync("/v1/files", logoForm), HttpStatusCode.Created));
        var company = await GetCompanyAsync(platform, companyId);
        await ExpectAsync(
            platform.PatchAsJsonAsync($"{Platform}/{companyId}", new { version = company.GetProperty("version").GetInt64(), logoFileId = logoId }),
            HttpStatusCode.OK);
        await SaveBillingAsync(platform);
        await SubscribeAsync(platform, companyId);
        var invoice = await IssuedAsync(platform, companyId, "2026-11-15");
        using var payment = new HttpRequestMessage(HttpMethod.Post, $"{Invoices}/{Id(invoice)}/payments")
        {
            Content = JsonContent.Create(new { method = "cash", reference = "R-1", paidOn = "2026-11-15", amount = Money(invoice, "total") }),
        };
        payment.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        await ExpectAsync(platform.SendAsync(payment), HttpStatusCode.Created);

        var admin = await AsAsync(adminId);
        using var role = new HttpRequestMessage(HttpMethod.Post, "/v1/roles")
        {
            Content = JsonContent.Create(new { name = "=2+5", permissions = Permissions("staff:view") }),
        };
        role.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var roleId = Id(await ExpectAsync(admin.SendAsync(role), HttpStatusCode.Created));
        var photoId = await UploadAsync(admin);
        await AddStaffAsync(companyId, $"Seed Staff {companyId:N}", roleId);

        var announcement = await ExpectAsync(
            platform.PostAsJsonAsync("/v1/platform/announcements", new { kind = "maintenance", title = "Notice", body = "Dummy text.", startsAt = "2026-01-05T00:00:00Z" }),
            HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"/v1/announcements/{Id(announcement)}/dismiss", null)).StatusCode);

        await using (var db = Factory.CreateDbContext(companyId))
        {
            db.Notifications.Add(new Notification { CompanyId = companyId, UserId = adminId, Type = NotificationType.PaymentReceived, Title = "Paid", Body = "Dummy." });
            db.NotificationPreferences.Add(new NotificationPreference { CompanyId = companyId, UserId = adminId, Type = NotificationType.PaymentReceived, EmailEnabled = true });
            db.UsageCounters.Add(new UsageCounter { CompanyId = companyId, Metric = "seed", Period = "2026-10", Value = 1 });
            await db.SaveChangesAsync();
        }

        Guid[] files = [photoId, logoId];
        var paths = new List<string>();
        foreach (var id in files)
        {
            paths.Add(Path.Combine(Factory.StorageRoot, await ScalarAsync($"select storage_key from files where id = '{id}'")));
        }

        return new Seeded(Id(invoice), files, paths);
    }

    private async Task<List<string>> ListAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(Factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var values = new List<string>();
        while (await reader.ReadAsync())
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }

    private async Task<string> ScalarAsync(string sql) => (await ListAsync(sql)).Single();

    /// <summary>Every table with a company, so that a new one cannot be forgotten by the export or the deletion.</summary>
    private Task<List<string>> TenantTablesAsync() => ListAsync(
        "select table_name::text from information_schema.columns where table_schema = 'public' and column_name = 'company_id' and table_name <> 'widgets' order by 1");

    /// <summary>The company row and every row of its tenant tables, as text.</summary>
    private async Task<string> RowsOfAsync(Guid companyId)
    {
        var rows = new StringBuilder(await ScalarAsync($"select t::text from companies t where id = '{companyId}'"));
        foreach (var table in (await TenantTablesAsync()).Where(t => t != "offboarding_requests"))
        {
            rows.Append('\n').Append(table).Append(": ").Append(
                await ScalarAsync($"select coalesce(string_agg(t::text, ';' order by t::text), '') from {table} t where company_id = '{companyId}'"));
        }

        return rows.ToString();
    }

    private sealed record Seeded(Guid InvoiceId, Guid[] FileIds, List<string> FilePaths);
}
