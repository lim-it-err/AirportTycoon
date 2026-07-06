using AirportTycoon.Core.Logging;
using AirportTycoon.Game.Runtime;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt041WarningCenterStateTests
{
    [Fact]
    public void WarningCenterAddsLatestWarningAndRemovesItOnClearEvent()
    {
        var center = new WarningCenterState();

        center.Apply(new SimEventRecord(
            TimeSpan.FromHours(6),
            1,
            "TurnAroundWarning",
            new[]
            {
                SimEventField.FromString("level", "WARN"),
                SimEventField.FromString("arrivalFlight", "TW4101"),
                SimEventField.FromString("departureFlight", "TW4102"),
                SimEventField.FromString("readyAt", "06:45"),
                SimEventField.FromString("slot", "06:40"),
            }));

        Assert.Equal(1, center.Count);
        Assert.Equal("TW4102 준비 시간 부족", center.Entries[0].Title);

        center.Apply(new SimEventRecord(
            TimeSpan.FromHours(6) + TimeSpan.FromMinutes(5),
            2,
            "TurnAroundWarningCleared",
            new[]
            {
                SimEventField.FromString("departureFlight", "TW4102"),
            }));

        Assert.Equal(0, center.Count);
    }
}
