using System.Text.Json;
using System.Text.Json.Serialization;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Secrets;
using Kalgee.Domain.Billing;
using Kalgee.Domain.Secrets;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Billing;

/// <summary>
/// The platform settings (TS-010 step 1, TS-011 step 2): one row of JSON per section, secrets in the secret store. The version of
/// the whole record is a counter in its own row (0 while nothing is saved); the row version of that row stops two writes at once.
/// </summary>
public sealed class PlatformSettingsService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly IAppDbContext _db;
    private readonly ISecretStore _secrets;

    public PlatformSettingsService(IAppDbContext db, ISecretStore secrets)
    {
        _db = db;
        _secrets = secrets;
    }

    public async Task<PlatformSettingsDto> GetAsync(CancellationToken cancellationToken)
    {
        var rows = await _db.PlatformSettings.AsNoTracking().ToDictionaryAsync(s => s.Section, cancellationToken);
        var saved = await _secrets.ListAsync(SecretValue.PlatformScope, cancellationToken);
        var states = Enum.GetValues<SecretName>()
            .Select(name => saved.TryGetValue(SecretNames.Of(name), out var last4)
                ? new SecretStateDto(name, true, last4)
                : new SecretStateDto(name, false))
            .ToList();
        var bank = Read<ProviderSettingsDto>(rows, PlatformSetting.BankVerification);
        return new PlatformSettingsDto(states, Revision(rows.GetValueOrDefault(PlatformSetting.Revision)))
        {
            Billing = Read<BillingSettingsDto>(rows, PlatformSetting.Billing),
            Email = Read<EmailSettingsDto>(rows, PlatformSetting.Email),
            Sms = Read<ProviderSettingsDto>(rows, PlatformSetting.Sms),
            Whatsapp = Read<ProviderSettingsDto>(rows, PlatformSetting.Whatsapp),
            StorageProvider = Read<StorageProvider?>(rows, PlatformSetting.Storage),
            BankVerification = bank,
            TaxTemplates = Read<IReadOnlyList<TaxTemplateDto>>(rows, PlatformSetting.TaxTemplates),
            RetentionDays = Read<int?>(rows, PlatformSetting.Retention),
            // PH-3 refuses to save bank details while this is false (REQ-016 AC 2).
            BankVerificationConfigured = !string.IsNullOrWhiteSpace(bank?.Provider)
                && saved.ContainsKey(SecretNames.Of(SecretName.BankVerificationApiKey)),
        };
    }

    /// <summary>The saved retention period of offboarding, or null while it is not saved.</summary>
    public async Task<int?> FindRetentionDaysAsync(CancellationToken cancellationToken) =>
        await _db.PlatformSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Section == PlatformSetting.Retention, cancellationToken) is { } row
            ? JsonSerializer.Deserialize<int?>(row.Value, Json)
            : null;

    /// <summary>The billing settings, or null while they are not saved; invoices need them.</summary>
    public Task<BillingSettingsDto?> FindBillingAsync(CancellationToken cancellationToken) =>
        FindAsync<BillingSettingsDto>(PlatformSetting.Billing, cancellationToken);

    /// <summary>The saved email settings, or null while they are not saved; they replace the configured SMTP values.</summary>
    public Task<EmailSettingsDto?> FindEmailAsync(CancellationToken cancellationToken) =>
        FindAsync<EmailSettingsDto>(PlatformSetting.Email, cancellationToken);

    /// <summary>The sections and secrets that are sent are saved together; the others stay.</summary>
    public async Task<PlatformSettingsDto> UpdateAsync(PlatformSettingsUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var secrets = request.Secrets ?? [];
        if (secrets.Count > 0 && !_secrets.IsConfigured)
        {
            throw new BusinessRuleException(BillingProblemCodes.SecretStoreNotConfigured, "Secrets cannot be saved: the secret store is not set up.");
        }

        var rows = await _db.PlatformSettings.ToDictionaryAsync(s => s.Section, cancellationToken);
        var revision = Revision(rows.GetValueOrDefault(PlatformSetting.Revision));
        if (request.Version != revision)
        {
            throw VersionConflict();
        }

        var sections = Sections(request).ToList();
        if (sections.Count == 0 && secrets.Count == 0)
        {
            return await GetAsync(cancellationToken);
        }

        sections.Add((PlatformSetting.Revision, revision + 1));
        foreach (var (section, value) in sections)
        {
            var text = JsonSerializer.Serialize(value, value.GetType(), Json);
            if (rows.TryGetValue(section, out var row))
            {
                row.Value = text;
            }
            else
            {
                _db.PlatformSettings.Add(new PlatformSetting { Section = section, Value = text });
            }
        }

        foreach (var secret in secrets)
        {
            await _secrets.SetAsync(SecretValue.PlatformScope, SecretNames.Of(secret.Name), secret.Value, cancellationToken);
        }

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || UniqueViolationRetry.IsUniqueViolation(ex))
        {
            // Another save won.
            throw VersionConflict();
        }

        return await GetAsync(cancellationToken);
    }

    /// <summary>The sections of the request in their stored form.</summary>
    private static IEnumerable<(string Section, object Value)> Sections(PlatformSettingsUpdateRequest request)
    {
        if (request.Billing is { } billing)
        {
            yield return (PlatformSetting.Billing, billing with
            {
                LegalName = billing.LegalName.Trim(),
                Gstin = Gstin.Parse(billing.Gstin, out _)!.Value,
                Address = billing.Address.Trim(),
            });
        }

        if (request.Email is { } email)
        {
            yield return (PlatformSetting.Email, email with
            {
                Host = email.Host.Trim(),
                From = email.From.Trim(),
                User = string.IsNullOrWhiteSpace(email.User) ? null : email.User.Trim(),
            });
        }

        if (request.Sms is { } sms)
        {
            yield return (PlatformSetting.Sms, sms);
        }

        if (request.Whatsapp is { } whatsapp)
        {
            yield return (PlatformSetting.Whatsapp, whatsapp);
        }

        if (request.StorageProvider is { } storage)
        {
            yield return (PlatformSetting.Storage, storage);
        }

        if (request.BankVerification is { } bank)
        {
            yield return (PlatformSetting.BankVerification, bank);
        }

        if (request.TaxTemplates is { } templates)
        {
            yield return (PlatformSetting.TaxTemplates, templates);
        }

        if (request.RetentionDays is { } days)
        {
            yield return (PlatformSetting.Retention, days);
        }
    }

    private static T? Read<T>(Dictionary<string, PlatformSetting> rows, string section) =>
        rows.TryGetValue(section, out var row) ? JsonSerializer.Deserialize<T>(row.Value, Json) : default;

    private static long Revision(PlatformSetting? row) => row is null ? 0 : JsonSerializer.Deserialize<long>(row.Value, Json);

    private static ConflictException VersionConflict() =>
        new("conflict-version", "The record was changed by someone else. Reload and try again.");

    private async Task<T?> FindAsync<T>(string section, CancellationToken cancellationToken)
        where T : class =>
        await _db.PlatformSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Section == section, cancellationToken) is { } row
            ? JsonSerializer.Deserialize<T>(row.Value, Json)
            : null;
}
