using System.Net;
using System.Net.Http.Json;

using Kalgee.IntegrationTests.Companies;
using Kalgee.IntegrationTests.TestSupport;

namespace Kalgee.IntegrationTests.Platform;

/// <summary>WB-1.1.4 finding F-2: a refusal decided by a unique index is an expected answer, not an error to be monitored.</summary>
public sealed class ExpectedRefusalLogTests : CompanyTestBase
{
    public ExpectedRefusalLogTests(PostgresFixture postgres)
        : base(postgres)
    {
    }

    // Only the errors of the writes are looked at: a background job of the test host may log while the schema is being created.
    private void AssertNoErrorForTheRefusedInsert() => Assert.DoesNotContain(
        Factory.Logs.Errors,
        e => e.Contains("INSERT INTO", StringComparison.Ordinal) || e.Contains("while saving", StringComparison.Ordinal));

    [Fact]
    [Trait("Scenario", "BE-020")]
    public async Task ARepeatedIdempotencyKey_HitsTheUniqueIndexWithoutAnErrorLog()
    {
        using var platform = await AsAsync(SuperAdminId);
        var body = CompanyBody("Gamma Stores", "GAMMA0003C");
        var key = Guid.NewGuid().ToString();

        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Platform) { Content = JsonContent.Create(body) };
            request.Headers.Add("Idempotency-Key", key);
            await ExpectAsync(platform.SendAsync(request), HttpStatusCode.Created);
        }

        AssertNoErrorForTheRefusedInsert();
    }

    [Fact]
    [Trait("Scenario", "BE-020")]
    public async Task ConcurrentDuplicateCreates_AreRefusedWithoutAnErrorLog()
    {
        using var platform = await AsAsync(SuperAdminId);
        for (var round = 0; round < 5; round++)
        {
            var body = CompanyBody($"Delta Mart {round}", $"DELTA000{round}D");
            var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => platform.PostAsJsonAsync(Platform, body)));

            Assert.Single(answers, a => a.StatusCode == HttpStatusCode.Created);
            Assert.Equal(5, answers.Count(a => a.StatusCode == HttpStatusCode.Conflict));
        }

        AssertNoErrorForTheRefusedInsert();
    }

    [Fact]
    [Trait("Scenario", "BE-020")]
    public async Task AnUnexpectedFailure_IsStillLoggedAtError()
    {
        using var anonymous = Anonymous();

        using var response = await anonymous.GetAsync("/v1/test-errors/boom");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.NotEmpty(Factory.Logs.Errors);
    }

    [Fact]
    [Trait("Scenario", "BE-020")]
    public async Task AnUntranslatedForeignKeyViolation_IsLoggedWithItsStateAndConstraint()
    {
        using var anonymous = Anonymous();

        using var response = await anonymous.GetAsync("/v1/test-errors/database");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains(Factory.Logs.Errors, e => e.Contains("23503", StringComparison.Ordinal) && e.Contains("fk_test_untranslated", StringComparison.Ordinal));
    }
}
