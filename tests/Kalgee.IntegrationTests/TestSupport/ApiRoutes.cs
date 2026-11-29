using System.Text.RegularExpressions;

namespace Kalgee.IntegrationTests.TestSupport;

/// <summary>The routes of a running API as the cross-tenant suite and the mobile-readiness check read them.</summary>
public static partial class ApiRoutes
{
    /// <summary>
    /// One entry per route and method, with constraints removed from the pattern (<c>/v1/roles/{roleId}</c>). The routes that only
    /// the tests map are left out. An endpoint without method metadata has the method <c>ANY</c>.
    /// </summary>
    public static IEnumerable<(string Method, string Path, RouteEndpoint Endpoint)> Of(IEnumerable<Endpoint> endpoints) =>
        from endpoint in endpoints.OfType<RouteEndpoint>()
        where endpoint.Metadata.GetMetadata<System.Reflection.MethodInfo>()?.DeclaringType?.Assembly != typeof(ApiRoutes).Assembly
        from method in endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["ANY"]
        select (method, Normalise(endpoint.RoutePattern.RawText!), endpoint);

    private static string Normalise(string pattern) => "/" + Parameter().Replace(pattern, "{$1}").Trim('/');

    [GeneratedRegex(@"\{\**(\w+)[^}]*\}")]
    private static partial Regex Parameter();
}
