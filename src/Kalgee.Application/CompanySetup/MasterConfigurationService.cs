using System.Text.Json;

using Kalgee.Application.Audit;
using Kalgee.Application.Auth;
using Kalgee.Application.Billing;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Limits;
using Kalgee.Application.Secrets;
using Kalgee.Domain.CompanySetup;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.CompanySetup;

public static class CompanySetupProblemCodes
{
    public const string FeatureManagedElsewhere = "feature-managed-elsewhere";
    public const string EcommerceNotInPlan = "ecommerce-not-in-plan";
}

/// <summary>
/// The Master Configuration of the company (TS-012 steps 6 to 9). The company, and with it the secret scope, comes from the request
/// only. Keys are only written and listed by their last characters; nothing is decrypted here.
/// </summary>
public sealed class MasterConfigurationService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string[] NotTaken = ["This feature does not take this field."];

    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly ICurrentUser _currentUser;
    private readonly ISecretStore _secrets;
    private readonly IAuditWriter _events;
    private readonly IEnumerable<IFeatureKeyValidator> _validators;

    public MasterConfigurationService(
        IAppDbContext db,
        ITenantContext tenant,
        ICurrentUser currentUser,
        ISecretStore secrets,
        IAuditWriter events,
        IEnumerable<IFeatureKeyValidator> validators)
    {
        _db = db;
        _tenant = tenant;
        _currentUser = currentUser;
        _secrets = secrets;
        _events = events;
        _validators = validators;
    }

    public async Task<MasterConfigurationDto> GetAsync(CancellationToken cancellationToken)
    {
        var companyId = CompanyId();
        var rows = await _db.MasterConfiguration.AsNoTracking().ToDictionaryAsync(e => e.FeatureCode, cancellationToken);
        var secrets = await _secrets.ListAsync(SecretScopes.Company(companyId), cancellationToken);
        var ecommerce = await EcommerceInPlanAsync(companyId, cancellationToken);
        var tax = await _db.CompanyTaxDefaults.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        return new MasterConfigurationDto(
            [.. FeatureCatalogue.All.Select(f => ToDto(f, rows.GetValueOrDefault(f.Code), secrets, ecommerce, tax))],
            _secrets.IsConfigured,
            ecommerce);
    }

    public async Task<MasterConfigurationFeatureDto> GetFeatureAsync(FeatureCode feature, CancellationToken cancellationToken) =>
        (await GetAsync(cancellationToken)).Features.Single(f => f.Code == feature);

    /// <summary>Saves the switch, the settings and the keys that were sent; the first save makes the row.</summary>
    public async Task<MasterConfigurationFeatureDto> UpdateAsync(
        string featureCode, MasterConfigurationFeatureUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var companyId = CompanyId();
        var feature = FeatureCatalogue.All.FirstOrDefault(f => MasterConfigurationEntry.CodeOf(f.Code) == featureCode)
            ?? throw new ValidationFailedException("featureCode", "Unknown feature.");
        if (!feature.Editable)
        {
            throw new BusinessRuleException(CompanySetupProblemCodes.FeatureManagedElsewhere, "The default tax is set on the tax settings page.");
        }

        var settings = request.Settings?.Normalized();
        var refused = settings?.PresentFields().Except(feature.Fields).ToDictionary(f => $"settings.{f}", _ => NotTaken);
        if (refused is { Count: > 0 })
        {
            throw new ValidationFailedException(refused);
        }

        var entry = await _db.MasterConfiguration.FirstOrDefaultAsync(e => e.FeatureCode == feature.Code, cancellationToken);
        var isNew = entry is null;
        entry ??= new MasterConfigurationEntry { FeatureCode = feature.Code };
        if (request.Enabled && !entry.Enabled && feature.NeedsEcommerce && !await EcommerceInPlanAsync(companyId, cancellationToken))
        {
            throw new BusinessRuleException(CompanySetupProblemCodes.EcommerceNotInPlan, "The plan does not include eCommerce.");
        }

        var keys = request.Secrets ?? [];
        CheckKeys(feature, keys);
        // 0 for a row that does not exist yet.
        RowVersion.Ensure(entry, request.Version);
        entry.Enabled = request.Enabled;
        if (settings is not null)
        {
            entry.Settings = JsonSerializer.Serialize(settings, Json);
        }

        if (isNew)
        {
            _db.MasterConfiguration.Add(entry);
        }
        else
        {
            // The row is written even when only a key changed, so its version moves with every save.
            _db.Entry(entry).Property(e => e.Enabled).IsModified = true;
        }

        try
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
            foreach (var key in keys)
            {
                await _secrets.SetAsync(SecretScopes.Company(companyId), MasterConfigurationEntry.SecretNameOf(feature.Code, key.Name), key.Value, cancellationToken);
            }

            await _db.SaveChangesAsync(cancellationToken);
            foreach (var key in keys)
            {
                await _events.WriteAsync(
                    new SecurityEvent(SecurityEvents.SecretSaved, _currentUser.UserId, companyId)
                    {
                        Target = MasterConfigurationEntry.SecretNameOf(feature.Code, key.Name),
                    },
                    cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (isNew && UniqueViolationRetry.IsUniqueViolation(ex))
        {
            // Another first save made the row meanwhile.
            throw new ConflictException("conflict-version", "The record was changed by someone else. Reload and try again.");
        }

        return await GetFeatureAsync(feature.Code, cancellationToken);
    }

    private void CheckKeys(FeatureDefinition feature, IReadOnlyList<FeatureSecretWriteDto> keys)
    {
        if (keys.Count == 0)
        {
            return;
        }

        if (!_secrets.IsConfigured)
        {
            throw new BusinessRuleException(BillingProblemCodes.SecretStoreNotConfigured, "Keys cannot be saved: the secret store is not set up.");
        }

        var errors = new Dictionary<string, string[]>();
        for (var i = 0; i < keys.Count; i++)
        {
            if (!feature.Keys.Contains(keys[i].Name))
            {
                errors[$"secrets[{i}].name"] = ["This feature does not take this key."];
            }
            else if (_validators.Single(v => v.Feature == feature.Code).Check(keys[i].Name, keys[i].Value) is { } error)
            {
                errors[$"secrets[{i}].value"] = [error];
            }
        }

        if (errors.Count > 0)
        {
            throw new ValidationFailedException(errors);
        }
    }

    /// <summary>The eCommerce flag of the latest subscription; as with the modules, a company that never had one is not held back.</summary>
    private async Task<bool> EcommerceInPlanAsync(Guid companyId, CancellationToken cancellationToken) =>
        await PlanLimitService.LatestOf(_db, companyId).Select(s => (bool?)s.Ecommerce).FirstOrDefaultAsync(cancellationToken) ?? true;

    private static MasterConfigurationFeatureDto ToDto(
        FeatureDefinition feature, MasterConfigurationEntry? entry, IReadOnlyDictionary<string, string?> saved, bool ecommerceInPlan,
        CompanyTaxDefaults? tax)
    {
        var settings = entry is null
            ? new MasterConfigurationSettingsDto()
            : JsonSerializer.Deserialize<MasterConfigurationSettingsDto>(entry.Settings, Json)!;
        var secrets = feature.Keys.Select(key =>
        {
            var mask = SecretMaskDto.Of(saved, MasterConfigurationEntry.SecretNameOf(feature.Code, key));
            return new FeatureSecretStateDto(key, mask.Configured, Required: true) { Last4 = mask.Last4 };
        }).ToList();
        var enabled = entry?.Enabled ?? false;
        var updatedAt = entry?.UpdatedAt;
        // The default tax has no row of its own: its state and rates come from the tax defaults (OQ-22).
        if (!feature.Editable)
        {
            settings = new MasterConfigurationSettingsDto { CgstRate = tax?.CgstRate, SgstRate = tax?.SgstRate, IgstRate = tax?.IgstRate };
            updatedAt = tax?.UpdatedAt;
        }

        var state = feature.Editable
            ? FeatureState.Evaluate(feature, enabled, ecommerceInPlan, settings.FilledFields(), [.. secrets.Where(s => s.Configured).Select(s => s.Name)])
            : FeatureState.OfDefaultTax(defaultsSaved: tax is not null);
        return new MasterConfigurationFeatureDto(
            feature.Code, feature.Group, feature.Name, enabled, state.Active, feature.Editable, settings, secrets, entry?.Version ?? 0)
        {
            InactiveReason = state.Reason,
            Missing = state.Missing,
            UpdatedAt = updatedAt,
        };
    }

    private Guid CompanyId() => _tenant.CompanyId ?? throw new ForbiddenException();
}
