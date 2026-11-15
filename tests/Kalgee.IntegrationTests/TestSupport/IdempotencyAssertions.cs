using System.Net;
using System.Text.Json;

namespace Kalgee.IntegrationTests.TestSupport;

/// <summary>
/// Shared helper for the acceptance criterion "a create request sent twice with the same idempotency key creates exactly
/// one record and the second call returns the first result" (WB-1.1.1). Reused for real create endpoints from Phase 2.
/// </summary>
public static class IdempotencyAssertions
{
    /// <param name="client">Client already carrying the sign-in of one user.</param>
    /// <param name="url">The create endpoint.</param>
    /// <param name="body">Creates a fresh request body for each call.</param>
    /// <param name="countRecords">Number of records the create produced so far.</param>
    public static async Task AssertCreateIsIdempotentAsync(HttpClient client, string url, Func<HttpContent> body, Func<Task<int>> countRecords)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(countRecords);

        var before = await countRecords();
        var key = Guid.NewGuid().ToString();

        var first = await Send(client, url, body(), key);
        var second = await Send(client, url, body(), key);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(first.StatusCode, second.StatusCode);
        Assert.True(
            JsonElement.DeepEquals(
                JsonDocument.Parse(await first.Content.ReadAsStringAsync()).RootElement,
                JsonDocument.Parse(await second.Content.ReadAsStringAsync()).RootElement),
            "The second response must carry the body of the first.");
        Assert.Equal(before + 1, await countRecords());
    }

    private static Task<HttpResponseMessage> Send(HttpClient client, string url, HttpContent content, string key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
        request.Headers.Add("Idempotency-Key", key);
        return client.SendAsync(request);
    }
}
