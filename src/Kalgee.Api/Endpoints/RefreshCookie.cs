namespace Kalgee.Api.Endpoints;

/// <summary>The web client's refresh token: out of reach of scripts, sent only to <c>/v1/auth</c> on the same site (SEC-BE-004).</summary>
public static class RefreshCookie
{
    public const string Name = "__Secure-kalgee_rt";

    /// <summary>The header that must accompany a request authenticated by the cookie (SEC-012).</summary>
    public const string CsrfHeader = "X-Requested-With";

    public const string CsrfHeaderValue = "kalgee-admin";

    private const string CookiePath = V1RouteGroup.Prefix + "/auth";

    public static void Append(HttpResponse response, string refreshToken, DateTimeOffset expiresAt)
    {
        ArgumentNullException.ThrowIfNull(response);
        var options = Options();
        options.Expires = expiresAt;
        response.Cookies.Append(Name, refreshToken, options);
    }

    public static void Expire(HttpResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        response.Cookies.Delete(Name, Options());
    }

    private static CookieOptions Options() => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = CookiePath,
        IsEssential = true,
    };
}
