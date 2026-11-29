using System.Text;

using Kalgee.Application.Auth;
using Kalgee.Application.Common;
using Kalgee.Domain.Users;

using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Kalgee.Infrastructure.Security;

/// <summary>
/// Access tokens (SEC-BE-003): JWT signed with HS256 only, 10 minutes, claims <c>sub</c>, <c>sid</c>, <c>cid</c> (absent for the
/// Super Admin) and <c>rk</c>. No permissions and no personal data in the token.
/// </summary>
public sealed class JwtTokenService : ITokenService
{
    public const string SessionClaim = "sid";
    public const string CompanyClaim = "cid";
    public const string RoleKindClaim = "rk";
    public const string ImpersonationClaim = "act";

    private static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);

    private readonly AuthOptions _options;
    private readonly JsonWebTokenHandler _handler = new();

    public JwtTokenService(IOptions<AuthOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value;
    }

    /// <summary>The validation rules of the API: algorithm pinned to HS256, issuer and audience checked, 30 s skew, time from <see cref="IClock"/>.</summary>
    public static TokenValidationParameters CreateValidationParameters(AuthOptions options, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(clock);
        return new TokenValidationParameters
        {
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            IssuerSigningKey = CreateKey(options),
            ValidateIssuerSigningKey = true,
            RequireSignedTokens = true,
            ValidIssuer = options.Issuer,
            ValidateIssuer = true,
            ValidAudience = options.Audience,
            ValidateAudience = true,
            RequireExpirationTime = true,
            ValidateLifetime = true,
            ClockSkew = ClockSkew,
            LifetimeValidator = (notBefore, expires, _, _) =>
            {
                var now = clock.UtcNow.UtcDateTime;
                return expires is { } end && end + ClockSkew > now && (notBefore is not { } start || start - ClockSkew <= now);
            },
            NameClaimType = JwtRegisteredClaimNames.Sub,
            RoleClaimType = RoleKindClaim,
        };
    }

    public static string ToClaim(RoleKind roleKind) => roleKind switch
    {
        RoleKind.SuperAdmin => "super_admin",
        RoleKind.CompanyAdmin => "company_admin",
        RoleKind.Staff => "staff",
        _ => throw new ArgumentOutOfRangeException(nameof(roleKind)),
    };

    public AccessToken Create(User user, Guid sessionId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(user);
        var claims = Claims(user, sessionId);
        if (user.CompanyId is { } companyId)
        {
            claims[CompanyClaim] = companyId.ToString();
        }

        return Sign(claims, now, now + AuthOptions.AccessTokenLifetime);
    }

    public AccessToken CreateImpersonation(User superAdmin, Guid sessionId, Guid companyId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(superAdmin);
        if (superAdmin.RoleKind != RoleKind.SuperAdmin)
        {
            throw new ArgumentException("Only the Super Admin can act as a company.", nameof(superAdmin));
        }

        var claims = Claims(superAdmin, sessionId);
        claims[CompanyClaim] = companyId.ToString();
        claims[ImpersonationClaim] = superAdmin.Id.ToString();
        return Sign(claims, now, now + AuthOptions.ImpersonationLifetime);
    }

    private static Dictionary<string, object> Claims(User user, Guid sessionId) => new()
    {
        [JwtRegisteredClaimNames.Sub] = user.Id.ToString(),
        [SessionClaim] = sessionId.ToString(),
        [RoleKindClaim] = ToClaim(user.RoleKind),
    };

    private AccessToken Sign(Dictionary<string, object> claims, DateTimeOffset now, DateTimeOffset expiresAt)
    {
        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            Claims = claims,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(CreateKey(_options), SecurityAlgorithms.HmacSha256),
        });
        return new AccessToken(token, expiresAt);
    }

    private static SymmetricSecurityKey CreateKey(AuthOptions options)
    {
        var bytes = Encoding.UTF8.GetBytes(options.SigningKey);
        if (bytes.Length < AuthOptions.MinSigningKeyBytes)
        {
            throw new InvalidOperationException("Auth:SigningKey must be at least 32 bytes (256 bits). Set it with user-secrets or the secret store.");
        }

        return new SymmetricSecurityKey(bytes) { KeyId = options.SigningKeyId };
    }
}
