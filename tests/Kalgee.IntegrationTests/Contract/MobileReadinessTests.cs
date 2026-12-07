using System.Text.Json;

using Kalgee.Api.Filters;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace Kalgee.IntegrationTests.Contract;

/// <summary>
/// BE-T-074 (TS-007 step 2, AC WB-1.1.5 #3): what the ERP Mobile App needs from <c>docs/api-contract.yaml</c> and from the API as
/// built: versioned routes, paged lists, <c>Idempotency-Key</c> on creates, device fields at sign-in and the push-token operations.
/// Operations marked <c>x-detail: outline</c> have no schemas yet; only their path is checked until their milestone defines them.
/// </summary>
public sealed class MobileReadinessTests : IDisposable
{
    private const string Health = "/health";

    /// <summary>Creates (POST answering 201) that deliberately take no <c>Idempotency-Key</c>, with the reason.</summary>
    private static readonly Dictionary<string, string> CreatesWithoutKey = new()
    {
        ["startImpersonation"] = "Issues a short-lived access token, not a record: replaying it would mean storing a credential (SEC-BE-010).",
    };

    private static readonly string[] Methods = ["get", "post", "put", "patch", "delete"];

    private static readonly JsonElement Contract = OpenApiContractTests.LoadContract();

    // The production composition; nothing here reaches the database.
    private readonly ApiFactory _factory = new("Host=127.0.0.1;Port=1;Database=none;Username=none", withTestModel: false);

    public void Dispose() => _factory.Dispose();

    [Fact]
    [Trait("Scenario", "BE-T-074")]
    public void BusinessPaths_AreVersioned()
    {
        var unversioned = Contract.GetProperty("paths").EnumerateObject().Select(p => p.Name)
            .Concat(BuiltEndpoints().Select(e => e.Path))
            .Where(path => path != Health && !path.StartsWith("/v1/", StringComparison.Ordinal))
            // The OpenAPI document of the Development host is a tool, not a business route.
            .Where(path => !path.StartsWith("/openapi/", StringComparison.Ordinal))
            .ToList();

        Assert.Empty(unversioned);
    }

    [Fact]
    [Trait("Batch", "WB-1.4.2")]
    [Trait("Scenario", "BE-T-074")]
    public void Lists_UseThePageEnvelopeAndTakePageAndPageSize()
    {
        var problems = new List<string>();
        var lists = 0;
        foreach (var operation in DetailedOperations())
        {
            foreach (var response in operation.Node.GetProperty("responses").EnumerateObject().Where(r => r.Name.StartsWith('2')))
            {
                if (JsonSchemaOf(Resolve(response.Value)) is not { } schema)
                {
                    continue;
                }

                var body = Resolve(schema);
                var isList = IsArray(body) || HasItems(body) || operation.Id.StartsWith("list", StringComparison.Ordinal);
                if (!isList)
                {
                    continue;
                }

                lists++;
                if (!IsPageEnvelope(schema, body))
                {
                    problems.Add($"{operation.Id}: the list is not a Page* envelope.");
                }

                var parameters = Parameters(operation.Node).Select(p => p.GetProperty("name").GetString()).ToList();
                if (!parameters.Contains("page") || !parameters.Contains("pageSize"))
                {
                    problems.Add($"{operation.Id}: page and pageSize are not declared.");
                }
            }
        }

        Assert.Empty(problems);
        Assert.True(lists >= 9, $"Only {lists} list operations were recognised.");
    }

    [Fact]
    [Trait("Scenario", "BE-T-074")]
    public void Creates_AcceptAnIdempotencyKey_InTheContractAndInTheApi()
    {
        var built = BuiltEndpoints().ToDictionary(e => (e.Method, e.Path));
        var problems = new List<string>();
        var creates = new List<string>();
        foreach (var operation in DetailedOperations())
        {
            var isCreate = operation.Method == "post" && operation.Node.GetProperty("responses").TryGetProperty("201", out _);
            var declares = Parameters(operation.Node).Any(p => p.GetProperty("name").GetString() == IdempotencyFilter.HeaderName);
            if (isCreate)
            {
                creates.Add(operation.Id);
                if (declares == CreatesWithoutKey.ContainsKey(operation.Id))
                {
                    problems.Add($"{operation.Id}: a create declares Idempotency-Key in the contract unless it is listed here with a reason (and then does not).");
                }
            }

            if (built.TryGetValue((operation.Method.ToUpperInvariant(), operation.Path), out var endpoint)
                && declares != (endpoint.Endpoint.Metadata.GetMetadata<IdempotencyKeyAccepted>() is not null))
            {
                problems.Add($"{operation.Id}: the contract and the API disagree about Idempotency-Key.");
            }
        }

        // A built endpoint that answers 201 is a create, whatever the contract says.
        foreach (var (_, method, path, endpoint) in BuiltEndpoints()
            .Where(e => e.Endpoint.Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>().Any(m => m.StatusCode == 201))
            .Select(e => (e.Endpoint, e.Method, e.Path, e.Endpoint)))
        {
            var name = endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName ?? $"{method} {path}";
            if (endpoint.Metadata.GetMetadata<IdempotencyKeyAccepted>() is null && !CreatesWithoutKey.ContainsKey(name))
            {
                problems.Add($"{name}: answers 201 without Idempotency-Key support.");
            }
        }

        Assert.Empty(problems);
        Assert.Subset(creates.ToHashSet(), CreatesWithoutKey.Keys.ToHashSet());
        Assert.True(creates.Count >= 5, $"Only {creates.Count} creates were recognised.");
    }

    [Fact]
    [Trait("Scenario", "BE-T-074")]
    public void Login_AcceptsTheDeviceFieldsOfAMobileClient()
    {
        var schemas = Contract.GetProperty("components").GetProperty("schemas");
        var login = schemas.GetProperty("LoginRequest");
        Assert.Contains("device", Strings(login.GetProperty("required")));
        Assert.Contains("mobile", Strings(login.GetProperty("properties").GetProperty("clientType").GetProperty("enum")));
        var device = schemas.GetProperty("DeviceInfo").GetProperty("properties");
        Assert.Equal(["appVersion", "name", "platform", "pushProvider", "pushToken"], device.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Superset(new HashSet<string> { "android", "ios" }, Strings(device.GetProperty("platform").GetProperty("enum")).ToHashSet());
        Assert.Superset(new HashSet<string> { "fcm", "apns" }, Strings(device.GetProperty("pushProvider").GetProperty("enum")).ToHashSet());
    }

    [Theory]
    [Trait("Scenario", "BE-T-074")]
    [InlineData("put")]
    [InlineData("delete")]
    public void PushTokenOperations_ExistForTheCurrentDevice(string method)
    {
        const string path = "/v1/devices/current/push-token";

        Assert.True(Contract.GetProperty("paths").GetProperty(path).TryGetProperty(method, out _));
        Assert.Contains(BuiltEndpoints(), e => string.Equals(e.Method, method, StringComparison.OrdinalIgnoreCase) && e.Path == path);
    }

    /// <summary>
    /// Stock postings (TS-017 MS-1.4 step 8, SEC-BE-019): a mobile retry must never post twice, so the key is required in the contract
    /// and in the API, and the posting completes it in its own transaction.
    /// </summary>
    [Theory]
    [Trait("Batch", "WB-1.4.2")]
    [Trait("Scenario", "BE-T-074")]
    [InlineData("postOpeningStock", "POST", "/v1/stock/opening")]
    [InlineData("createStockAdjustment", "POST", "/v1/stock/adjustments")]
    [InlineData("approveRequest", "POST", "/v1/approvals/{approvalId}/approve")]
    public void PostingRoutes_RequireTheKey(string operationId, string method, string path)
    {
        var operation = DetailedOperations().Single(o => o.Id == operationId);
        var key = Parameters(operation.Node).Single(p => p.GetProperty("name").GetString() == IdempotencyFilter.HeaderName);
        Assert.True(key.TryGetProperty("required", out var required) && string.Equals(required.ToString(), "true", StringComparison.OrdinalIgnoreCase), $"{operationId}: the contract must require Idempotency-Key.");

        var accepted = BuiltEndpoints().Single(e => e.Method == method && e.Path == path).Endpoint.Metadata.GetMetadata<IdempotencyKeyAccepted>();
        Assert.Equal(new IdempotencyKeyAccepted(Required: true, CompletesInTransaction: true), accepted);
    }

    private IEnumerable<(string Method, string Path, RouteEndpoint Endpoint)> BuiltEndpoints() =>
        ApiRoutes.Of(_factory.Services.GetRequiredService<EndpointDataSource>().Endpoints);

    private static IEnumerable<(string Id, string Method, string Path, JsonElement Node)> DetailedOperations() =>
        from path in Contract.GetProperty("paths").EnumerateObject()
        from operation in path.Value.EnumerateObject()
        where Methods.Contains(operation.Name) && !operation.Value.TryGetProperty("x-detail", out _)
        select (operation.Value.GetProperty("operationId").GetString()!, operation.Name, path.Name, operation.Value);

    private static JsonElement Resolve(JsonElement node)
    {
        while (node.TryGetProperty("$ref", out var reference))
        {
            node = reference.GetString()!.TrimStart('#', '/').Split('/').Aggregate(Contract, (current, part) => current.GetProperty(part));
        }

        return node;
    }

    private static IEnumerable<JsonElement> Parameters(JsonElement operation) =>
        operation.TryGetProperty("parameters", out var parameters) ? parameters.EnumerateArray().Select(Resolve) : [];

    private static JsonElement? JsonSchemaOf(JsonElement response) =>
        response.TryGetProperty("content", out var content) && content.TryGetProperty("application/json", out var json)
            ? json.GetProperty("schema")
            : null;

    private static bool IsArray(JsonElement schema) => schema.TryGetProperty("type", out var type) && type.GetString() == "array";

    /// <summary>An object with an <c>items</c> array, also inside <c>allOf</c> (the shape of a page).</summary>
    /// <summary>A Page* schema, or one built on PageMeta with its own items and totals (a report: price history, valuation).</summary>
    private static bool IsPageEnvelope(JsonElement schema, JsonElement resolved) =>
        (schema.TryGetProperty("$ref", out var reference) && reference.GetString()!.StartsWith("#/components/schemas/Page", StringComparison.Ordinal))
        || (resolved.TryGetProperty("allOf", out var allOf) && allOf.EnumerateArray().Any(part =>
            part.TryGetProperty("$ref", out var partRef) && partRef.GetString() == "#/components/schemas/PageMeta"));

    private static bool HasItems(JsonElement schema) =>
        (schema.TryGetProperty("properties", out var properties) && properties.TryGetProperty("items", out var items) && IsArray(Resolve(items)))
        || (schema.TryGetProperty("allOf", out var allOf) && allOf.EnumerateArray().Any(part => HasItems(Resolve(part))));

    private static List<string> Strings(JsonElement array) => [.. array.EnumerateArray().Select(v => v.GetString()!)];
}
