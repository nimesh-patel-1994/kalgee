using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.IntegrationTests.Companies;
using Kalgee.IntegrationTests.TestSupport;

using Npgsql;

namespace Kalgee.IntegrationTests.CompanySetup;

/// <summary>Helpers of the catalogue and tax tests (TS-013, TS-014). Test data only.</summary>
public abstract class CatalogueTestBase : CompanyTestBase
{
    protected CatalogueTestBase(PostgresFixture postgres)
        : base(postgres)
    {
    }

    protected static Task<HttpResponseMessage> PostAsync(HttpClient client, string url, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return client.SendAsync(request);
    }

    protected static Task<JsonElement> CreateAsync(HttpClient client, string url, object body) =>
        ExpectAsync(PostAsync(client, url, body), HttpStatusCode.Created);

    protected static async Task<List<JsonElement>> ItemsAsync(HttpClient client, string url) =>
        [.. (await ExpectAsync(client.GetAsync(url), HttpStatusCode.OK)).GetProperty("items").EnumerateArray()];

    protected static Guid IdOf(JsonElement item) => item.GetProperty("id").GetGuid();

    protected static string? Str(JsonElement item, string property) =>
        item.TryGetProperty(property, out var value) && value.ValueKind != JsonValueKind.Null ? value.GetString() : null;

    protected static long VersionOf(JsonElement item) => item.GetProperty("version").GetInt64();

    protected async Task<string> ScalarAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(Factory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (string)(await command.ExecuteScalarAsync())!;
    }
}
