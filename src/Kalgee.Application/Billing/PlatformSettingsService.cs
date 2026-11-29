using System.Text.Json;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Billing;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Billing;

/// <summary>
/// The platform settings (TS-010 step 1). Only the billing section is stored until BE-032, so its row version is the version of
/// the whole record (0 while nothing is saved).
/// </summary>
public sealed class PlatformSettingsService
{
    private readonly IAppDbContext _db;

    public PlatformSettingsService(IAppDbContext db)
    {
        _db = db;
    }

    public async Task<PlatformSettingsDto> GetAsync(CancellationToken cancellationToken)
    {
        var row = await BillingRow().AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        return new PlatformSettingsDto([], row?.Version ?? 0) { Billing = row is null ? null : Read(row) };
    }

    /// <summary>The billing settings, or null while they are not saved; invoices need them.</summary>
    public async Task<BillingSettingsDto?> FindBillingAsync(CancellationToken cancellationToken) =>
        await BillingRow().AsNoTracking().FirstOrDefaultAsync(cancellationToken) is { } row ? Read(row) : null;

    public async Task<PlatformSettingsDto> UpdateAsync(PlatformSettingsUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Secrets is { Count: > 0 })
        {
            throw new BusinessRuleException(BillingProblemCodes.SecretStoreNotConfigured, "Secrets cannot be saved yet: the secret store is not set up.");
        }

        var row = await BillingRow().FirstOrDefaultAsync(cancellationToken);
        if (request.Version != (row?.Version ?? 0))
        {
            throw VersionConflict();
        }

        if (request.Billing is { } billing)
        {
            var value = JsonSerializer.Serialize(
                billing with
                {
                    LegalName = billing.LegalName.Trim(),
                    Gstin = Gstin.Parse(billing.Gstin, out _)!.Value,
                    Address = billing.Address.Trim(),
                },
                JsonSerializerOptions.Web);
            if (row is null)
            {
                _db.PlatformSettings.Add(new PlatformSetting { Section = PlatformSetting.Billing, Value = value });
            }
            else
            {
                row.Value = value;
            }

            try
            {
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (UniqueViolationRetry.IsUniqueViolation(ex))
            {
                // Another first save of the section won.
                throw VersionConflict();
            }
        }

        return await GetAsync(cancellationToken);
    }

    private static BillingSettingsDto Read(PlatformSetting row) => JsonSerializer.Deserialize<BillingSettingsDto>(row.Value, JsonSerializerOptions.Web)!;

    private static ConflictException VersionConflict() =>
        new("conflict-version", "The record was changed by someone else. Reload and try again.");

    private IQueryable<PlatformSetting> BillingRow() => _db.PlatformSettings.Where(s => s.Section == PlatformSetting.Billing);
}
