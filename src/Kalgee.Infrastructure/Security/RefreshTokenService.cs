using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

using Kalgee.Application.Auth;

namespace Kalgee.Infrastructure.Security;

/// <summary>32 random bytes from the system CSPRNG as base64url; only the SHA-256 hash is ever stored (SEC-BE-004, SEC-BE-005).</summary>
public sealed class RefreshTokenService : IRefreshTokenService
{
    private const int TokenBytes = 32;

    public SecretToken Create()
    {
        var value = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
        return new SecretToken(value, Hash(value));
    }

    public byte[] Hash(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return SHA256.HashData(Encoding.UTF8.GetBytes(token));
    }
}
