using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Tax;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Purchasing;

/// <summary>Rates of purchasing documents come from the tax master (TS-014, TS-025 shared rules).</summary>
internal static class PurchaseRates
{
    /// <summary>422 <c>rate-not-in-tax-master</c> unless every rate is one of the company's tax system.</summary>
    public static async Task EnsureKnownAsync(IAppDbContext db, IEnumerable<decimal> rates, CancellationToken cancellationToken)
    {
        var systemId = await db.CompanyTaxDefaults.AsNoTracking().Select(d => (Guid?)d.TaxSystemId).FirstOrDefaultAsync(cancellationToken)
            ?? await db.TaxSystems.Where(s => s.Code == TaxSystem.IndiaGst).Select(s => s.Id).SingleAsync(cancellationToken);
        var wanted = rates.Distinct().ToList();
        var known = await db.TaxRates.AsNoTracking().Where(r => r.TaxSystemId == systemId && wanted.Contains(r.Rate)).Select(r => r.Rate)
            .ToListAsync(cancellationToken);
        if (wanted.Except(known).Any())
        {
            throw new BusinessRuleException(TaxProblemCodes.RateNotInTaxMaster, "The GST rate is not a rate of the tax system.");
        }
    }
}
