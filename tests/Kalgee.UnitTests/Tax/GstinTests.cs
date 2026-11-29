using Kalgee.Domain.Tax;

namespace Kalgee.UnitTests.Tax;

/// <summary>The GSTIN, PAN and GST state rules (TS-005 step 2).</summary>
public sealed class GstinTests
{
    [Theory]
    [Trait("Scenario", "BE-T-058")]
    [InlineData("27AAPFU0939F1ZV")]
    [InlineData("24AAAAA0000A1Z8")]
    public void Parse_ValidNumber_IsAccepted(string text)
    {
        var gstin = Gstin.Parse(text, out var error);

        Assert.Equal(GstinError.None, error);
        Assert.NotNull(gstin);
        Assert.Equal(text, gstin.Value);
        Assert.Equal(text, gstin.ToString());
        Assert.Equal(text[..2], gstin.StateCode);
        Assert.Equal(text.Substring(2, 10), gstin.Pan);
    }

    /// <summary>The example of the acceptance criteria has a wrong check character; the valid one is 8 (tech spec C-2).</summary>
    [Fact]
    [Trait("Scenario", "BE-T-058")]
    public void Parse_WrongCheckCharacter_IsRefused()
    {
        Assert.Null(Gstin.Parse("24AAAAA0000A1Z5", out var error));
        Assert.Equal(GstinError.CheckCharacter, error);
        Assert.Equal('8', Gstin.CheckCharacter("24AAAAA0000A1Z"));
    }

    [Theory]
    [Trait("Scenario", "BE-T-058")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("24AAAAA0000A1Z")]
    [InlineData("24AAAAA0000A1Z88")]
    [InlineData("2XAAAAA0000A1Z8")]
    [InlineData("24AAAA00000A1Z8")]
    [InlineData("24AAAAA0000A0Z8")]
    [InlineData("24AAAAA0000A1X8")]
    [InlineData("24AAAAA0000A1Z-")]
    [InlineData("24AAAAA 000A1Z8")]
    public void Parse_BadFormat_IsRefused(string? text)
    {
        Assert.Null(Gstin.Parse(text, out var error));
        Assert.Equal(GstinError.Format, error);
    }

    [Theory]
    [Trait("Scenario", "BE-T-058")]
    [InlineData("00")]
    [InlineData("39")]
    [InlineData("40")]
    [InlineData("96")]
    [InlineData("98")]
    public void Parse_UnknownStateCode_IsRefusedEvenWithARightCheckCharacter(string state)
    {
        var first14 = state + "AAAAA0000A1Z";

        Assert.Null(Gstin.Parse(first14 + Gstin.CheckCharacter(first14), out var error));
        Assert.Equal(GstinError.StateCode, error);
    }

    [Fact]
    [Trait("Scenario", "BE-T-058")]
    public void Parse_LowerCaseWithSpaces_IsNormalised()
    {
        var gstin = Gstin.Parse("  27aapfu0939f1zv \n", out _);

        Assert.Equal("27AAPFU0939F1ZV", gstin?.Value);
    }

    [Fact]
    [Trait("Scenario", "BE-T-058")]
    public void Parse_EveryStateCode_IsAccepted()
    {
        Assert.Equal(40, GstStates.All.Count);
        Assert.All(GstStates.All, state =>
        {
            var first14 = state.Code + "AAAAA0000A1Z";
            Assert.NotNull(Gstin.Parse(first14 + Gstin.CheckCharacter(first14), out _));
        });
    }

    [Fact]
    [Trait("Scenario", "BE-T-061")]
    public void Pan_ThatIsNotCharacters3To12OfTheGstin_DoesNotMatch()
    {
        var gstin = Gstin.Parse("24AAAAA0000A1Z8", out _)!;

        Assert.True(Pan.Parse(" aaaaa0000a ")!.Matches(gstin));
        Assert.False(Pan.Parse("AAAAA0001A")!.Matches(gstin));
        Assert.Equal("AAAAA0000A", Pan.Parse("aaaaa0000a")!.ToString());
        Assert.Throws<ArgumentNullException>(() => Pan.Parse("AAAAA0000A")!.Matches(null!));
    }

    [Theory]
    [Trait("Scenario", "BE-T-061")]
    [InlineData(null)]
    [InlineData("AAAA0000A")]
    [InlineData("AAAAA00000")]
    [InlineData("AAAAA0000AA")]
    public void Pan_BadFormat_IsRefused(string? text) => Assert.Null(Pan.Parse(text));
}
