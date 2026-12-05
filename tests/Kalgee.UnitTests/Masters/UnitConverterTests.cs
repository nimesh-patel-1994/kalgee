using Kalgee.Domain.Masters;

namespace Kalgee.UnitTests.Masters;

/// <summary>Unit conversions (TS-013 step 3, BE-T-096, AC WB-1.3.1 #3).</summary>
[Trait("Batch", "WB-1.3.1")]
[Trait("Scenario", "BE-T-096")]
public sealed class UnitConverterTests
{
    private static readonly Guid Box = Guid.NewGuid();
    private static readonly Guid Pcs = Guid.NewGuid();
    private static readonly Guid Dozen = Guid.NewGuid();
    private static readonly Guid Kg = Guid.NewGuid();

    private static readonly UnitConversion[] Conversions =
    [
        new() { FromUnitId = Box, ToUnitId = Pcs, Factor = 12 },
        new() { FromUnitId = Dozen, ToUnitId = Pcs, Factor = 12.5m },
    ];

    [Fact]
    public void TwoBoxesOfTwelve_Are24Pieces() =>
        Assert.Equal(new ConvertedQuantity(24, false, ConversionPath.Direct), UnitConverter.Convert(2, Box, Pcs, 0, Conversions));

    [Fact]
    public void PiecesToBoxes_UsesTheInverse_AndRoundsToTheDecimalsAskedFor() =>
        Assert.Equal(new ConvertedQuantity(0.1667m, true, ConversionPath.Inverse), UnitConverter.Convert(2, Pcs, Box, 4, Conversions));

    [Fact]
    public void TwoUnitsOfOneBase_ConvertThroughIt() =>
        Assert.Equal(new ConvertedQuantity(0.96m, false, ConversionPath.ViaBase), UnitConverter.Convert(1, Box, Dozen, 3, Conversions));

    [Theory]
    [InlineData(2.5, 0, 3, true)]
    [InlineData(2.4, 0, 2, true)]
    [InlineData(2.125, 2, 2.13, true)]
    [InlineData(2.5, 1, 2.5, false)]
    public void SameUnit_KeepsTheQuantity_RoundedHalfAwayFromZero(double quantity, int decimals, double result, bool rounded) =>
        Assert.Equal(
            new ConvertedQuantity((decimal)result, rounded, ConversionPath.Same),
            UnitConverter.Convert((decimal)quantity, Kg, Kg, decimals, []));

    [Fact]
    public void UnitsWithNothingInCommon_HaveNoConversion()
    {
        Assert.Null(UnitConverter.Convert(1, Box, Kg, 3, Conversions));
        Assert.Null(UnitConverter.Convert(1, Kg, Box, 3, Conversions));
    }
}
