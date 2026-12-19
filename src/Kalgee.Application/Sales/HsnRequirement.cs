using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Sales;

namespace Kalgee.Application.Sales;

/// <summary>
/// Whether the company must write six-digit HSN codes on a date (REQ-087, OQ-97, TS-033 step 6). Nothing asks for them in PH-2;
/// WB-3.4.1 replaces <see cref="NoSixDigitHsnRequirement"/> with the turnover tracker.
/// </summary>
public interface IHsnRequirement
{
    Task<bool> RequiresSixDigitsAsync(Guid companyId, DateOnly onDate, CancellationToken cancellationToken);
}

/// <summary>The PH-2 answer: no.</summary>
public sealed class NoSixDigitHsnRequirement : IHsnRequirement
{
    public Task<bool> RequiresSixDigitsAsync(Guid companyId, DateOnly onDate, CancellationToken cancellationToken) => Task.FromResult(false);
}

internal static class HsnRequirementCheck
{
    /// <summary>422 <c>hsn-six-digits-required</c> for the first product whose code is too short, when the company must use six digits.</summary>
    public static async Task EnsureAsync(
        IHsnRequirement requirement, Guid companyId, DateOnly date, IEnumerable<(int LineIndex, string ItemName, string HsnCode)> products, CancellationToken cancellationToken)
    {
        if (!await requirement.RequiresSixDigitsAsync(companyId, date, cancellationToken))
        {
            return;
        }

        foreach (var (lineIndex, itemName, hsnCode) in products)
        {
            if (!HsnDigitsPolicy.IsAllowed(hsnCode, requireSixDigits: true))
            {
                throw new BusinessRuleException(SalesProblemCodes.HsnSixDigitsRequired, $"{itemName} needs an HSN code of at least 6 digits.")
                {
                    Extensions = new Dictionary<string, object> { ["lineIndex"] = lineIndex },
                };
            }
        }
    }
}
