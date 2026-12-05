namespace Kalgee.Domain.Masters;

public enum ConversionPath
{
    Same,
    Direct,
    Inverse,
    ViaBase,
}

public sealed record ConvertedQuantity(decimal Result, bool Rounded, ConversionPath Path);

/// <summary>Converts a quantity between two units (TS-013 step 3).</summary>
public static class UnitConverter
{
    /// <param name="quantity">The quantity in the from-unit.</param>
    /// <param name="fromUnitId">The unit of the quantity.</param>
    /// <param name="toUnitId">The unit asked for.</param>
    /// <param name="toDecimals">The decimals of the to-unit; the result is rounded to them, half away from zero.</param>
    /// <param name="conversions">At least the conversions of the two units (those whose from-unit is one of them).</param>
    /// <returns>Null when the two units have no conversion: same, direct, inverse or through a shared base unit.</returns>
    public static ConvertedQuantity? Convert(
        decimal quantity, Guid fromUnitId, Guid toUnitId, int toDecimals, IReadOnlyCollection<UnitConversion> conversions)
    {
        ArgumentNullException.ThrowIfNull(conversions);
        if (fromUnitId == toUnitId)
        {
            return Rounded(quantity, ConversionPath.Same);
        }

        var from = conversions.FirstOrDefault(c => c.FromUnitId == fromUnitId);
        var to = conversions.FirstOrDefault(c => c.FromUnitId == toUnitId);
        if (from?.ToUnitId == toUnitId)
        {
            return Rounded(quantity * from.Factor, ConversionPath.Direct);
        }

        if (to?.ToUnitId == fromUnitId)
        {
            return Rounded(quantity / to.Factor, ConversionPath.Inverse);
        }

        return from is not null && from.ToUnitId == to?.ToUnitId
            ? Rounded(quantity * from.Factor / to.Factor, ConversionPath.ViaBase)
            : null;

        ConvertedQuantity Rounded(decimal exact, ConversionPath path)
        {
            var result = Math.Round(exact, toDecimals, MidpointRounding.AwayFromZero);
            return new ConvertedQuantity(result, result != exact, path);
        }
    }
}
