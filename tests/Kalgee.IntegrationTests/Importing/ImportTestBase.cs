using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using Kalgee.IntegrationTests.CompanySetup;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Importing;

/// <summary>Helpers of the import and export tests (TS-015). Every file holds made-up test data.</summary>
public abstract class ImportTestBase : CatalogueTestBase
{
    protected const string Jobs = "/v1/import-jobs";

    protected ImportTestBase(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected static byte[] Csv(params string[] lines) => Encoding.UTF8.GetBytes(string.Join("\r\n", lines));

    protected static Task<HttpResponseMessage> SendFileAsync(HttpClient client, string entity, byte[] content, string fileName = "data.csv")
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent(content), "file", fileName } };
        var request = new HttpRequestMessage(HttpMethod.Post, $"/v1/imports/{entity}") { Content = form };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return client.SendAsync(request);
    }

    /// <summary>Uploads and reads the job again: the tests process it within the upload request.</summary>
    protected static async Task<JsonElement> UploadFileAsync(HttpClient client, string entity, params string[] lines) =>
        await JobAsync(client, IdOf(await ExpectAsync(SendFileAsync(client, entity, Csv(lines)), HttpStatusCode.Created)));

    protected static Task<JsonElement> JobAsync(HttpClient client, Guid jobId) => ExpectAsync(client.GetAsync($"{Jobs}/{jobId}"), HttpStatusCode.OK);

    protected static async Task<List<JsonElement>> RowsAsync(HttpClient client, JsonElement job, string? status = null) =>
        await ItemsAsync(client, $"{Jobs}/{IdOf(job)}/rows?pageSize=100" + (status is null ? string.Empty : "&status=" + status));

    protected static Task<HttpResponseMessage> ConfirmAsync(HttpClient client, JsonElement job, string? key = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"{Jobs}/{IdOf(job)}/confirm") { Content = JsonContent.Create(new { version = VersionOf(job) }) };
        request.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return client.SendAsync(request);
    }

    /// <summary>Confirms a previewed job and returns it as it is afterwards.</summary>
    protected static async Task<JsonElement> ImportAsync(HttpClient client, JsonElement job)
    {
        await ExpectAsync(ConfirmAsync(client, job), HttpStatusCode.Accepted);
        return await JobAsync(client, IdOf(job));
    }

    protected static string Status(JsonElement job) => job.GetProperty("status").GetString()!;

    protected static (int Total, int Valid, int Invalid) Counts(JsonElement job) =>
        (job.GetProperty("totalRows").GetInt32(), job.GetProperty("validRows").GetInt32(), job.GetProperty("invalidRows").GetInt32());

    protected static (int Created, int Updated, int Unchanged) Results(JsonElement job) =>
        (job.GetProperty("createdCount").GetInt32(), job.GetProperty("updatedCount").GetInt32(), job.GetProperty("unchangedCount").GetInt32());

    /// <summary>The code and column of every error of a row.</summary>
    protected static List<(string Code, string? Column)> ErrorsOf(JsonElement row) =>
        [.. row.GetProperty("errors").EnumerateArray().Select(e => (Str(e, "code")!, Str(e, "column")))];
}
