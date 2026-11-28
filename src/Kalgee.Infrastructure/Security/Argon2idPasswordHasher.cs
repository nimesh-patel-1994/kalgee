using System.Globalization;
using System.Security.Cryptography;
using System.Text;

using Kalgee.Application.Auth;

using Konscious.Security.Cryptography;

namespace Kalgee.Infrastructure.Security;

/// <summary>
/// Argon2id with the OWASP minimum parameters (m = 19 MiB, t = 2, p = 1), 16-byte salt, 32-byte hash, stored as a PHC string
/// <c>$argon2id$v=19$m=19456,t=2,p=1$salt$hash</c> (SEC-BE-001). A hash made with other parameters still verifies and is
/// reported for re-hashing.
/// </summary>
public sealed class Argon2idPasswordHasher : IPasswordHasher
{
    private const string Algorithm = "argon2id";
    private const int ArgonVersion = 19;
    private const int MemoryKib = 19 * 1024;
    private const int Iterations = 2;
    private const int Parallelism = 1;
    private const int SaltBytes = 16;
    private const int HashBytes = 32;

    // Upper bounds for parameters read from a stored hash, so a damaged row cannot ask for unbounded work.
    private const int MaxMemoryKib = 1024 * 1024;
    private const int MaxIterations = 10;
    private const int MaxParallelism = 8;

    private readonly Lazy<string> _dummyHash;

    public Argon2idPasswordHasher()
    {
        _dummyHash = new Lazy<string>(() => Hash(Convert.ToHexString(RandomNumberGenerator.GetBytes(16))));
    }

    public string Hash(string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Compute(password, salt, MemoryKib, Iterations, Parallelism, HashBytes);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"${Algorithm}$v={ArgonVersion}$m={MemoryKib},t={Iterations},p={Parallelism}${Encode(salt)}${Encode(hash)}");
    }

    public bool Verify(string password, string hash, out bool needsRehash)
    {
        ArgumentNullException.ThrowIfNull(password);
        needsRehash = false;
        if (!TryParse(hash, out var parameters))
        {
            return false;
        }

        var actual = Compute(password, parameters.Salt, parameters.MemoryKib, parameters.Iterations, parameters.Parallelism, parameters.Hash.Length);
        if (!CryptographicOperations.FixedTimeEquals(actual, parameters.Hash))
        {
            return false;
        }

        needsRehash = parameters.MemoryKib != MemoryKib || parameters.Iterations != Iterations || parameters.Parallelism != Parallelism
            || parameters.Salt.Length != SaltBytes || parameters.Hash.Length != HashBytes;
        return true;
    }

    public void VerifyDummy(string password) => Verify(password, _dummyHash.Value, out _);

    private static byte[] Compute(string password, byte[] salt, int memoryKib, int iterations, int parallelism, int length)
    {
        using var argon = new Argon2id(Encoding.UTF8.GetBytes(password))
        {
            Salt = salt,
            MemorySize = memoryKib,
            Iterations = iterations,
            DegreeOfParallelism = parallelism,
        };
        return argon.GetBytes(length);
    }

    private static bool TryParse(string? phc, out Parameters parameters)
    {
        parameters = default;
        var parts = (phc ?? string.Empty).Split('$');
        if (parts.Length != 6 || parts[0].Length != 0 || parts[1] != Algorithm || parts[2] != $"v={ArgonVersion}")
        {
            return false;
        }

        var costs = parts[3].Split(',');
        if (costs.Length != 3
            || !TryCost(costs[0], "m=", MaxMemoryKib, out var memory)
            || !TryCost(costs[1], "t=", MaxIterations, out var iterations)
            || !TryCost(costs[2], "p=", MaxParallelism, out var parallelism)
            || memory < 8 * parallelism)
        {
            return false;
        }

        try
        {
            parameters = new Parameters(memory, iterations, parallelism, Decode(parts[4]), Decode(parts[5]));
        }
        catch (FormatException)
        {
            return false;
        }

        return parameters.Salt.Length >= 8 && parameters.Hash.Length >= 16;
    }

    private static bool TryCost(string text, string prefix, int max, out int value)
    {
        value = 0;
        return text.StartsWith(prefix, StringComparison.Ordinal)
            && int.TryParse(text.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out value)
            && value >= 1
            && value <= max;
    }

    // PHC strings use base64 without padding.
    private static string Encode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=');

    private static byte[] Decode(string text) => Convert.FromBase64String(text.PadRight(text.Length + ((4 - (text.Length % 4)) % 4), '='));

    private readonly record struct Parameters(int MemoryKib, int Iterations, int Parallelism, byte[] Salt, byte[] Hash);
}
