using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Simulation;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt053StandOccupancyTimeTests
{
    [Fact]
    public void PostOccupancyStandReassignDoesNotMoveDisplayedStandStartTime()
    {
        var scenario = new AirportScenario(
            "stand-occupancy-start",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(8),
            new[]
            {
                new FlightRotationPlan(
                    "ROT-5301",
                    "HL5301",
                    "AT5301",
                    "AT5302",
                    TimeSpan.FromHours(6),
                    TimeSpan.FromHours(7),
                    35,
                    aircraftTypeId: "B738"),
            },
            new[]
            {
                new StandDefinition("G1", StandType.ContactSingle),
                new StandDefinition("G2", StandType.ContactSingle),
            },
            new[]
            {
                new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35),
            });
        var simulation = new M0Simulation(
            new ManualSimClock(scenario.StartTime),
            new SeededRng(5301),
            scenario,
            new InMemorySimEventSink(),
            allowLegacyPostOccupancyStandReassign: true);

        simulation.AdvanceBy(TimeSpan.FromMinutes(10));
        var result = simulation.ReassignStand("AT5302", "G2");
        var snapshot = simulation.GetBoardSnapshot();

        Assert.True(result.Applied);
        Assert.Contains(snapshot.Stands, stand =>
            stand.StandId == "G2" &&
            stand.DepartureFlightNumber == "AT5302" &&
            stand.OccupiedFromTime == TimeSpan.FromHours(6));
        Assert.Contains(snapshot.StandAllocations, allocation =>
            allocation.StandId == "G2" &&
            allocation.DepartureFlightNumber == "AT5302" &&
            allocation.OccupiedFromTime == TimeSpan.FromHours(6));
    }
}
