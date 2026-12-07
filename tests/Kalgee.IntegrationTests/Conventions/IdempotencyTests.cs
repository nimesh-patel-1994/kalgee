using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

using Kalgee.Infrastructure.Idempotency;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.IntegrationTests.Conventions;

public sealed class IdempotencyTests : ApiTestBase
{
    private const string Url = "/v1/test-widgets";

    public IdempotencyTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    private static HttpRequestMessage Create(object body, Guid key, int? delayMs = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key.ToString());
        if (delayMs is { } delay)
        {
            request.Headers.Add(TestEndpoints.DelayHeader, delay.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return request;
    }

    private async Task<int> CountWidgetsAsync()
    {
        await using var db = Factory.CreateDbContext(CompanyA);
        return await db.Widgets.CountAsync();
    }

    [Fact]
    [Trait("Scenario", "BE-T-016")]
    public async Task Post_SameKeyTwice_CreatesOneRecordAndReplaysTheFirstResult()
    {
        using var client = ClientFor(UserA, CompanyA);
        var key = Guid.NewGuid();

        var first = await client.SendAsync(Create(new { name = "once" }, key));
        var second = await client.SendAsync(Create(new { name = "once" }, key));

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.True(JsonElement.DeepEquals(await ReadJsonAsync(first), await ReadJsonAsync(second)));
        Assert.Equal(1, await CountWidgetsAsync());
    }

    [Fact]
    [Trait("Scenario", "BE-T-016")]
    public async Task SharedHelper_CreateEndpoint_IsIdempotent()
    {
        using var client = ClientFor(UserA, CompanyA);

        await IdempotencyAssertions.AssertCreateIsIdempotentAsync(client, Url, () => JsonContent.Create(new { name = "helper" }), CountWidgetsAsync);
    }

    [Fact]
    [Trait("Scenario", "BE-T-016")]
    public async Task Post_WithoutKey_CreatesARecordEachTime()
    {
        using var client = ClientFor(UserA, CompanyA);

        await client.PostAsJsonAsync(Url, new { name = "a" });
        await client.PostAsJsonAsync(Url, new { name = "a" });

        Assert.Equal(2, await CountWidgetsAsync());
    }

    [Fact]
    [Trait("Scenario", "BE-T-017")]
    public async Task Post_SameKeyDifferentBody_Returns422KeyReused()
    {
        using var client = ClientFor(UserA, CompanyA);
        var key = Guid.NewGuid();
        await client.SendAsync(Create(new { name = "first" }, key));

        var response = await client.SendAsync(Create(new { name = "different" }, key));

        await AssertProblemAsync(response, 422, "idempotency-key-reused");
        Assert.Equal(1, await CountWidgetsAsync());
    }

    [Fact]
    [Trait("Scenario", "BE-T-018")]
    public async Task Post_TwoConcurrentRequestsWithOneKey_CreateOneRecord()
    {
        using var client = ClientFor(UserA, CompanyA);
        var key = Guid.NewGuid();

        var responses = await Task.WhenAll(
            client.SendAsync(Create(new { name = "race" }, key, delayMs: 800)),
            client.SendAsync(Create(new { name = "race" }, key, delayMs: 800)));

        Assert.Contains(responses, r => r.StatusCode == HttpStatusCode.Created);
        foreach (var response in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
        {
            await AssertProblemAsync(response, 409, "idempotency-in-progress");
        }

        Assert.Equal(1, await CountWidgetsAsync());
    }

    [Fact]
    [Trait("Scenario", "BE-T-019")]
    public async Task Post_SameKeyByTwoUsers_CreatesTwoIndependentRecords()
    {
        using var first = ClientFor(UserA, CompanyA);
        using var second = ClientFor(UserA2, CompanyA);
        var key = Guid.NewGuid();

        var r1 = await first.SendAsync(Create(new { name = "same" }, key));
        var r2 = await second.SendAsync(Create(new { name = "same" }, key));

        Assert.Equal(HttpStatusCode.Created, r1.StatusCode);
        Assert.Equal(HttpStatusCode.Created, r2.StatusCode);
        Assert.NotEqual((await ReadJsonAsync(r1)).GetProperty("id").GetGuid(), (await ReadJsonAsync(r2)).GetProperty("id").GetGuid());
        Assert.Equal(2, await CountWidgetsAsync());
    }

    [Fact]
    [Trait("Scenario", "BE-005")]
    public async Task Post_InvalidBodyThenValidBodyWithSameKey_FailedRequestDoesNotConsumeTheKey()
    {
        using var client = ClientFor(UserA, CompanyA);
        var key = Guid.NewGuid();

        var invalid = await client.SendAsync(Create(new { name = string.Empty }, key));
        var valid = await client.SendAsync(Create(new { name = "fixed" }, key));

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.Created, valid.StatusCode);
    }

    [Fact]
    [Trait("Scenario", "BE-005")]
    public async Task Post_KeyNotAUuid_Returns400()
    {
        using var client = ClientFor(UserA, CompanyA);
        var request = new HttpRequestMessage(HttpMethod.Post, Url) { Content = JsonContent.Create(new { name = "x" }) };
        request.Headers.Add("Idempotency-Key", "not-a-uuid");

        await AssertProblemAsync(await client.SendAsync(request), 400, "validation-failed");
    }

    [Fact]
    [Trait("Scenario", "BE-005")]
    public async Task Post_SameKeyAfterRetentionExpired_StartsANewRequest()
    {
        using var client = ClientFor(UserA, CompanyA);
        var key = Guid.NewGuid();
        await client.SendAsync(Create(new { name = "old" }, key));
        Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddDays(8);

        var response = await client.SendAsync(Create(new { name = "old" }, key));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(2, await CountWidgetsAsync());
    }

    [Fact]
    [Trait("Scenario", "BE-005")]
    public async Task Cleanup_ExpiredKeys_AreDeletedAndFreshOnesKept()
    {
        using var client = ClientFor(UserA, CompanyA);
        await client.SendAsync(Create(new { name = "old" }, Guid.NewGuid()));
        Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddDays(6);
        await client.SendAsync(Create(new { name = "newer" }, Guid.NewGuid()));
        Factory.Clock.UtcNow = Factory.Clock.UtcNow.AddDays(2);

        await using var db = Factory.CreateDbContext(null);
        var deleted = await IdempotencyCleanupService.CleanAsync(db, Factory.Clock, CancellationToken.None);

        Assert.Equal(1, deleted);
        Assert.Equal(1, await db.IdempotencyKeys.CountAsync());
    }

    private static HttpRequestMessage CreateAt(string url, object body, Guid key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key.ToString());
        return request;
    }

    [Fact]
    [Trait("Scenario", "BE-005")]
    public async Task Post_SameKeyAndBodyDifferentQueryString_Returns422KeyReused()
    {
        using var client = ClientFor(UserA, CompanyA);
        var key = Guid.NewGuid();
        await client.SendAsync(CreateAt(Url + "?mode=a", new { name = "q" }, key));

        var response = await client.SendAsync(CreateAt(Url + "?mode=b", new { name = "q" }, key));

        await AssertProblemAsync(response, 422, "idempotency-key-reused");
        Assert.Equal(1, await CountWidgetsAsync());
    }

    [Fact]
    [Trait("Scenario", "BE-005")]
    public async Task Post_SameKeyAndBodyInAnotherCompany_Returns422KeyReused()
    {
        using var inA = ClientFor(UserA, CompanyA);
        using var inB = ClientFor(UserA, CompanyB);
        var key = Guid.NewGuid();
        await inA.SendAsync(Create(new { name = "tenant" }, key));

        var response = await inB.SendAsync(Create(new { name = "tenant" }, key));

        await AssertProblemAsync(response, 422, "idempotency-key-reused");
        Assert.Equal(1, await CountWidgetsAsync());
    }

    [Fact]
    [Trait("Scenario", "BE-005")]
    public async Task Post_HandlerReturnsPlainObject_IsCompletedAndReplayedAs200()
    {
        using var client = ClientFor(UserA, CompanyA);
        var key = Guid.NewGuid();

        var first = await client.SendAsync(CreateAt(Url + "/plain", new { name = "plain" }, key));
        var second = await client.SendAsync(CreateAt(Url + "/plain", new { name = "plain" }, key));

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.True(JsonElement.DeepEquals(await ReadJsonAsync(first), await ReadJsonAsync(second)));
        Assert.Equal(1, await CountWidgetsAsync());
    }

    [Fact]
    [Trait("Scenario", "BE-005")]
    public async Task Post_HandlerReturnsIResultWithoutStatusCode_FailsLoudlyAndReleasesTheKey()
    {
        using var client = ClientFor(UserA, CompanyA);

        var response = await client.SendAsync(CreateAt(Url + "/no-status", new { }, Guid.NewGuid()));

        await AssertProblemAsync(response, 500, "internal-error");
        await using var db = Factory.CreateDbContext(null);
        Assert.Equal(0, await db.IdempotencyKeys.CountAsync());
    }

    [Fact]
    [Trait("Scenario", "BE-005")]
    public async Task Post_BodyOver1MbWithKey_Returns413Problem()
    {
        using var client = ClientFor(UserA, CompanyA);
        var request = new HttpRequestMessage(HttpMethod.Post, Url)
        {
            Content = new StringContent("{\"name\":\"" + new string('x', (1024 * 1024) + 10) + "\"}", System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());

        await AssertProblemAsync(await client.SendAsync(request), 413, "payload-too-large");
    }

    [Fact]
    [Trait("Scenario", "BE-005")]
    public async Task Begin_WinnerReleasedBetweenInsertViolationAndSelect_StartsInsteadOfFailing()
    {
        var userId = UserA;
        var key = Guid.NewGuid();
        var hash = new byte[] { 1, 2, 3 };
        var options = Microsoft.Extensions.Options.Options.Create(new Kalgee.Application.Common.Idempotency.IdempotencyOptions());
        await using (var winnerDb = Factory.CreateDbContext(null))
        {
            var winner = await new IdempotencyStore(winnerDb, Factory.Clock, options).BeginAsync(userId, CompanyA, key, "POST", Url, hash, allowTakeover: false, CancellationToken.None);
            Assert.Equal(Kalgee.Application.Common.Idempotency.IdempotencyOutcome.Started, winner.Outcome);
        }

        // The loser's SELECT (after its insert hit the unique index) finds the row already released by the winner.
        var releaser = new ReleaseBeforeSelectInterceptor(Factory.ConnectionString);
        var dbOptions = new DbContextOptionsBuilder<TestDbContext>()
            .UseNpgsql(Factory.ConnectionString)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(releaser)
            .Options;
        await using var loserDb = new TestDbContext(dbOptions, new Kalgee.Application.Common.RequestContext());

        var decision = await new IdempotencyStore(loserDb, Factory.Clock, options).BeginAsync(userId, CompanyA, key, "POST", Url, hash, allowTakeover: false, CancellationToken.None);

        Assert.True(releaser.Fired);
        Assert.Equal(Kalgee.Application.Common.Idempotency.IdempotencyOutcome.Started, decision.Outcome);
    }

    private sealed class ReleaseBeforeSelectInterceptor : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
    {
        private readonly string _connectionString;

        public ReleaseBeforeSelectInterceptor(string connectionString)
        {
            _connectionString = connectionString;
        }

        public bool Fired { get; private set; }

        public override async ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
            System.Data.Common.DbCommand command,
            Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(command);
            if (!Fired && command.CommandText.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
            {
                Fired = true;
                await using var connection = new Npgsql.NpgsqlConnection(_connectionString);
                await connection.OpenAsync(cancellationToken);
                await using var delete = new Npgsql.NpgsqlCommand("DELETE FROM idempotency_keys", connection);
                await delete.ExecuteNonQueryAsync(cancellationToken);
            }

            return result;
        }
    }
}
