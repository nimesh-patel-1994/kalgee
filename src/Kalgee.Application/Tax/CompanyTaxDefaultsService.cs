using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Tax;

/// <summary>The default tax of the company (TS-014 step 3). The change is audited with the old and new values.</summary>
public sealed class CompanyTaxDefaultsService
{
    private readonly IAppDbContext _db;
    private readonly TaxRateChangeService _changes;

    public CompanyTaxDefaultsService(IAppDbContext db, TaxRateChangeService changes)
    {
        _db = db;
        _changes = changes;
    }

    public async Task<CompanyTaxDefaultsDto> GetAsync(CancellationToken cancellationToken)
    {
        var row = await _db.CompanyTaxDefaults.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        return ToDto(row, await SystemOfAsync(row, cancellationToken));
    }

    public async Task<CompanyTaxDefaultsSavedDto> UpdateAsync(CompanyTaxDefaultsUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var row = await _db.CompanyTaxDefaults.FirstOrDefaultAsync(cancellationToken);
        var system = await SystemOfAsync(row, cancellationToken);
        var isNew = row is null;
        row ??= new CompanyTaxDefaults { TaxSystemId = system.Id };
        // 0 for a row that does not exist yet.
        RowVersion.Ensure(row, request.Version);
        if (!CompanyTaxDefaults.IsValidSplit(request.CgstRate, request.SgstRate, request.IgstRate))
        {
            throw new BusinessRuleException(TaxProblemCodes.InvalidTaxSplit, "CGST and SGST must be equal, and IGST their sum.");
        }

        if (!await _db.TaxRates.AnyAsync(r => r.TaxSystemId == system.Id && r.Rate == request.IgstRate, cancellationToken))
        {
            throw new BusinessRuleException(TaxProblemCodes.RateNotInTaxMaster, "The IGST rate is not a rate of the tax system.");
        }

        var oldRates = isNew ? null : new GstRates(row.CgstRate, row.SgstRate, row.IgstRate);
        var newRates = new GstRates(request.CgstRate, request.SgstRate, request.IgstRate);
        var productsUpdated = 0;
        row.CgstRate = request.CgstRate;
        row.SgstRate = request.SgstRate;
        row.IgstRate = request.IgstRate;
        row.PricesIncludeTax = request.PricesIncludeTax;
        if (isNew)
        {
            _db.CompanyTaxDefaults.Add(row);
        }

        try
        {
            // The defaults, the products that follow them and the record of the change are saved together or not at all.
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
            // The defaults first: a save that lost a race is refused before a product moves.
            await _db.SaveChangesAsync(cancellationToken);
            if (newRates != oldRates)
            {
                productsUpdated = await _changes.RecordDefaultChangeAsync(oldRates, newRates, cancellationToken);
                await _db.SaveChangesAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (isNew && UniqueViolationRetry.IsUniqueViolation(ex))
        {
            // Another first save made the row meanwhile.
            throw new ConflictException("conflict-version", "The record was changed by someone else. Reload and try again.");
        }

        var saved = ToDto(row, system);
        return new CompanyTaxDefaultsSavedDto(
            saved.Configured, saved.TaxSystemCode, saved.Currency, saved.PricesIncludeTax, saved.Version, productsUpdated)
        {
            CgstRate = saved.CgstRate,
            SgstRate = saved.SgstRate,
            IgstRate = saved.IgstRate,
            UpdatedAt = saved.UpdatedAt,
        };
    }

    private static CompanyTaxDefaultsDto ToDto(CompanyTaxDefaults? row, TaxSystem system) =>
        new(row is not null, system.Code, system.Currency, row?.PricesIncludeTax ?? false, row?.Version ?? 0)
        {
            CgstRate = row?.CgstRate,
            SgstRate = row?.SgstRate,
            IgstRate = row?.IgstRate,
            UpdatedAt = row?.UpdatedAt,
        };

    /// <summary>The system of the saved defaults, and India GST before the first save.</summary>
    private async Task<TaxSystem> SystemOfAsync(CompanyTaxDefaults? row, CancellationToken cancellationToken)
    {
        var systems = _db.TaxSystems.AsNoTracking();
        return row is null
            ? await systems.SingleAsync(s => s.Code == TaxSystem.IndiaGst, cancellationToken)
            : await systems.SingleAsync(s => s.Id == row.TaxSystemId, cancellationToken);
    }
}
