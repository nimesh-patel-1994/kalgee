using System.Security.Cryptography;
using System.Text;

using Kalgee.Application.Billing;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Secrets;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Kalgee.Application.Secrets;

/// <summary>Configuration section <c>Secrets</c>. The value comes from user-secrets or the deployed secret store, never from the database.</summary>
public sealed class SecretsOptions
{
    public const string SectionName = "Secrets";

    /// <summary>32 random bytes as base64. Empty or unusable: secrets cannot be saved or used; the rest of the API runs.</summary>
    public string MasterKey { get; set; } = string.Empty;
}

/// <summary>Encrypted values by scope and name (TS-011 step 1, SEC-BE-012).</summary>
public interface ISecretStore
{
    /// <summary>True when a usable master key is configured.</summary>
    bool IsConfigured { get; }

    /// <summary>Encrypts the value and adds or replaces it in the context; the caller's save stores it.</summary>
    Task SetAsync(string scope, string name, string value, CancellationToken cancellationToken);

    /// <summary>The saved names of the scope with their last characters; nothing is decrypted.</summary>
    Task<IReadOnlyDictionary<string, string?>> ListAsync(string scope, CancellationToken cancellationToken);

    /// <summary>The clear value for one use by the server, or null when none is saved. Every use is logged.</summary>
    Task<string?> ReadAsync(string scope, string name, CancellationToken cancellationToken);
}

/// <summary>
/// AES-256-GCM with a new random 96-bit nonce per write; scope and name are the additional data, so a value moved to another row
/// does not decrypt.
/// shortcut(BE-032): one master key (version 1) at a time; add the older keys by version when the key is first rotated.
/// </summary>
public sealed partial class SecretStore : ISecretStore
{
    private const int KeyBytes = 32;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;
    private const int CurrentKeyVersion = 1;

    /// <summary>Shorter values show no characters at all: four of them would be half the secret or more.</summary>
    private const int MinLengthForLast4 = 9;

    private readonly IAppDbContext _db;
    private readonly ILogger<SecretStore> _logger;
    private readonly byte[]? _key;

    public SecretStore(IAppDbContext db, IOptions<SecretsOptions> options, ILogger<SecretStore> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _db = db;
        _logger = logger;
        _key = ParseKey(options.Value.MasterKey);
    }

    public bool IsConfigured => _key is not null;

    public async Task SetAsync(string scope, string name, string value, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);
        var key = Key();
        var clear = Encoding.UTF8.GetBytes(value);
        var nonce = RandomNumberGenerator.GetBytes(NonceBytes);
        var ciphertext = new byte[clear.Length];
        var tag = new byte[TagBytes];
        using (var aes = new AesGcm(key, TagBytes))
        {
            aes.Encrypt(nonce, clear, ciphertext, tag, AdditionalData(scope, name));
        }

        CryptographicOperations.ZeroMemory(clear);
        var row = await _db.SecretValues.FirstOrDefaultAsync(s => s.Scope == scope && s.Name == name, cancellationToken);
        if (row is null)
        {
            row = new SecretValue { Scope = scope, Name = name };
            _db.SecretValues.Add(row);
        }

        row.Ciphertext = ciphertext;
        row.Nonce = nonce;
        row.Tag = tag;
        row.KeyVersion = CurrentKeyVersion;
        row.Last4 = value.Length >= MinLengthForLast4 ? value[^4..] : null;
    }

    public async Task<IReadOnlyDictionary<string, string?>> ListAsync(string scope, CancellationToken cancellationToken) =>
        await _db.SecretValues.Where(s => s.Scope == scope).ToDictionaryAsync(s => s.Name, s => s.Last4, cancellationToken);

    public async Task<string?> ReadAsync(string scope, string name, CancellationToken cancellationToken)
    {
        var row = await _db.SecretValues.AsNoTracking().FirstOrDefaultAsync(s => s.Scope == scope && s.Name == name, cancellationToken);
        if (row is null)
        {
            return null;
        }

        var key = Key();
        var clear = new byte[row.Ciphertext.Length];
        try
        {
            using var aes = new AesGcm(key, TagBytes);
            aes.Decrypt(row.Nonce, row.Ciphertext, row.Tag, clear, AdditionalData(scope, name));
        }
        catch (CryptographicException)
        {
            // A different master key, or a changed row.
            LogUnreadable(scope, name, row.KeyVersion);
            throw;
        }

        var value = Encoding.UTF8.GetString(clear);
        CryptographicOperations.ZeroMemory(clear);
        LogUsed(scope, name, row.KeyVersion);
        return value;
    }

    private static byte[]? ParseKey(string? text)
    {
        var buffer = new byte[KeyBytes + 3];
        return Convert.TryFromBase64String(text?.Trim() ?? string.Empty, buffer, out var length) && length == KeyBytes
            ? buffer[..KeyBytes]
            : null;
    }

    private static byte[] AdditionalData(string scope, string name) => Encoding.UTF8.GetBytes($"{scope}\n{name}");

    private byte[] Key() => _key ?? throw new BusinessRuleException(
        BillingProblemCodes.SecretStoreNotConfigured, "The secret store is not set up: Secrets:MasterKey must be 32 random bytes in base64.");

    [LoggerMessage(Level = LogLevel.Information, Message = "Secret {SecretScope}/{SecretName} used (key version {KeyVersion})")]
    private partial void LogUsed(string secretScope, string secretName, int keyVersion);

    [LoggerMessage(Level = LogLevel.Error, Message = "Secret {SecretScope}/{SecretName} (key version {KeyVersion}) cannot be decrypted with the configured master key")]
    private partial void LogUnreadable(string secretScope, string secretName, int keyVersion);
}
