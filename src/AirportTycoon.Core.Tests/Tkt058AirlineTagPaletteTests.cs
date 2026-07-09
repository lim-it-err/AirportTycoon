using AirportTycoon.Game.Runtime;
using Xunit;

namespace AirportTycoon.Core.Tests;

public class Tkt058AirlineTagPaletteTests
{
    [Theory]
    [InlineData("KE1234", "#7EB6E8")]
    [InlineData("OZ1234", "#D9B25C")]
    [InlineData("7C1234", "#E8946B")]
    [InlineData("TW1234", "#A8C86B")]
    [InlineData("LJ1234", "#A88BD4")]
    [InlineData("BX1234", "#D48BA6")]
    [InlineData("ZZ1234", "#D48BA6")]
    public void PaletteUsesOnlyFixedDesignColors(string flightNumber, string expectedHex)
    {
        Assert.Equal(expectedHex, AirlineTagPalette.ResolveHex(flightNumber));
    }

    [Theory]
    [InlineData("7C2101", "7C")]
    [InlineData("ke9001", "KE")]
    [InlineData("AT1001", "OTHER")]
    public void AirlineCodeExtractionHandlesDigitCodeAndFallback(string flightNumber, string expectedCode)
    {
        Assert.Equal(expectedCode, AirlineTagPalette.ExtractAirlineCode(flightNumber));
    }
}
