using System.Security.Cryptography;

using Kalgee.Application.Audit;
using Kalgee.Application.Auth;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Secrets;
using Kalgee.Domain.CompanySetup;

namespace Kalgee.Application.CompanySetup;

/// <summary>The keys of a feature for one use by the server. <paramref name="Values"/> is empty unless the feature is active.</summary>
public sealed record FeatureKeys(FeatureState State, IReadOnlyDictionary<FeatureSecretName, string> Values)
{
    /// <summary>The state only: printing must never show a key.</summary>
    public override string ToString() => State.ToString();
}

/// <summary>What later phases ask before they use a provider for the company in the tenant context (TS-012 steps 7 and 9).</summary>
public interface IFeatureGate
{
    Task<bool> IsActiveAsync(FeatureCode feature, CancellationToken cancellationToken);

    /// <summary>
    /// The decrypted keys of an active feature; every one is recorded as <c>secret-used</c>. A key that no longer decrypts (changed
    /// master key) makes the feature inactive with <c>keys-needed</c>: it has to be saved again.
    /// </summary>
    Task<FeatureKeys> ReadKeysAsync(FeatureCode feature, CancellationToken cancellationToken);
}

public sealed class FeatureGate : IFeatureGate
{
    private static readonly Dictionary<FeatureSecretName, string> None = [];

    private readonly MasterConfigurationService _configuration;
    private readonly ITenantContext _tenant;
    private readonly ICurrentUser _currentUser;
    private readonly ISecretStore _secrets;
    private readonly IAuditWriter _events;

    public FeatureGate(
        MasterConfigurationService configuration, ITenantContext tenant, ICurrentUser currentUser, ISecretStore secrets, IAuditWriter events)
    {
        _configuration = configuration;
        _tenant = tenant;
        _currentUser = currentUser;
        _secrets = secrets;
        _events = events;
    }

    public async Task<bool> IsActiveAsync(FeatureCode feature, CancellationToken cancellationToken) =>
        (await _configuration.GetFeatureAsync(feature, cancellationToken)).Active;

    public async Task<FeatureKeys> ReadKeysAsync(FeatureCode feature, CancellationToken cancellationToken)
    {
        var companyId = _tenant.CompanyId ?? throw new ForbiddenException();
        var current = await _configuration.GetFeatureAsync(feature, cancellationToken);
        if (!current.Active)
        {
            return new FeatureKeys(new FeatureState(false, current.InactiveReason, current.Missing), None);
        }

        var values = new Dictionary<FeatureSecretName, string>();
        foreach (var key in FeatureCatalogue.Of(feature).Keys)
        {
            var name = MasterConfigurationEntry.SecretNameOf(feature, key);
            try
            {
                values[key] = await _secrets.ReadAsync(SecretScopes.Company(companyId), name, cancellationToken)
                    ?? throw new InvalidOperationException($"The key {name} of an active feature is gone.");
            }
            catch (CryptographicException)
            {
                // The secret store has logged it.
                return new FeatureKeys(FeatureState.KeysNeeded([key]), None);
            }

            await _events.WriteAsync(new SecurityEvent(SecurityEvents.SecretUsed, _currentUser.UserId, companyId) { Target = name }, cancellationToken);
        }

        return new FeatureKeys(new FeatureState(true, null, []), values);
    }
}
