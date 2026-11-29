using System.Net.Http.Json;
using System.Text.Json;

namespace Kalgee.IntegrationTests.TestSupport;

/// <summary>Base of the integration tests: an API on its own empty database, plus helpers for signed-in test clients.</summary>
[Collection(PostgresCollection.Name)]
public abstract class ApiTestBase : IAsyncLifetime
{
    protected static readonly Guid CompanyA = Guid.Parse("aaaaaaaa-0000-7000-8000-000000000001");
    protected static readonly Guid CompanyB = Guid.Parse("bbbbbbbb-0000-7000-8000-000000000002");
    protected static readonly Guid UserA = Guid.Parse("aaaaaaaa-1111-7000-8000-000000000001");
    protected static readonly Guid UserA2 = Guid.Parse("aaaaaaaa-1111-7000-8000-000000000002");

    private readonly PostgresFixture _postgres;

    protected ApiTestBase(PostgresFixture postgres)
    {
        _postgres = postgres;
    }

    protected ApiFactory Factory { get; private set; } = null!;

    protected virtual string Environment => "Development";

    public virtual async Task InitializeAsync()
    {
        Factory = new ApiFactory(await _postgres.CreateDatabaseAsync(), Environment);
        Configure(Factory);
        await Factory.CreateSchemaAsync();
    }

    /// <summary>For settings that must be in place before the host starts.</summary>
    protected virtual void Configure(ApiFactory factory)
    {
    }

    public async Task DisposeAsync() => await Factory.DisposeAsync();

    protected HttpClient ClientFor(Guid? userId, Guid? companyId)
    {
        var client = Factory.CreateClient();
        if (userId is { } user)
        {
            Factory.StandInSessions[user] = true;
            client.DefaultRequestHeaders.Add(TestAuthStartupFilter.UserHeader, user.ToString());
        }

        if (companyId is { } company)
        {
            client.DefaultRequestHeaders.Add(TestAuthStartupFilter.CompanyHeader, company.ToString());
        }

        return client;
    }

    protected static Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        ReadBufferedAsync(response);

    private static async Task<JsonElement> ReadBufferedAsync(HttpResponseMessage response)
    {
        await response.Content.LoadIntoBufferAsync();
        return JsonElement.Parse(await response.Content.ReadAsStringAsync());
    }

    protected static async Task AssertProblemAsync(HttpResponseMessage response, int status, string code)
    {
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await ReadJsonAsync(response);
        Assert.Equal(code, body.GetProperty("code").GetString());
        Assert.Equal("urn:kalgee:problem:" + code, body.GetProperty("type").GetString());
        Assert.Equal(status, body.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(body.GetProperty("traceId").GetString()));
    }
}
