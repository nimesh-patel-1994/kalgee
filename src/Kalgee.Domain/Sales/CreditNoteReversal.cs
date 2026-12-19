namespace Kalgee.Domain.Sales;

/// <summary>The pro rata reversal of an invoice line by credit notes (TS-033 step 1), as <c>DebitNote</c> does for bills. Pure.</summary>
public static class CreditNoteReversal
{
    /// <summary>What can still be returned of a line: sold less what earlier notes took back.</summary>
    public static decimal Returnable(decimal lineQuantity, decimal returnedQuantity) => lineQuantity - returnedQuantity;

    /// <summary>
    /// The taxable value of <paramref name="quantity"/> of a line, from the taxable value stored on the invoice line (so a discount is
    /// already in it). The return that takes the last quantity takes the remainder, so the notes of a line add up to the line exactly.
    /// </summary>
    /// <param name="lineTaxable">The taxable value of the whole invoice line.</param>
    /// <param name="lineQuantity">The quantity of the whole invoice line.</param>
    /// <param name="returnedQuantity">What earlier notes returned.</param>
    /// <param name="reversedTaxable">What earlier notes reversed.</param>
    /// <param name="quantity">The quantity of this return, within <see cref="Returnable"/>.</param>
    public static decimal Taxable(decimal lineTaxable, decimal lineQuantity, decimal returnedQuantity, decimal reversedTaxable, decimal quantity) =>
        quantity == Returnable(lineQuantity, returnedQuantity)
            ? lineTaxable - reversedTaxable
            : Math.Round(lineTaxable * quantity / lineQuantity, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// One tax component (CGST, SGST or IGST) of a return: the return that takes the last quantity takes the stored tax of the line less
    /// what earlier notes reversed, so a full return in several parts reverses exactly the tax of the line; otherwise the computed amount.
    /// </summary>
    public static decimal Tax(decimal computed, decimal lineTax, decimal reversedTax, bool takesLastQuantity) =>
        takesLastQuantity ? lineTax - reversedTax : computed;
}
