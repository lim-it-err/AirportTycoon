using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Simulation;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt041WarningCenterTests
{
    [Fact]
    public void TurnaroundWarningEmitsClearEventWhenConditionDisappears()
    {
        var scenario = CreateTurnaroundScenario();
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(4101), scenario, sink);

        var warningResult = simulation.ReassignSlotDeep("TW4101", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(10));
        var clearResult = simulation.ReassignSlotDeep("TW4101", TimeSpan.FromHours(6));

        Assert.True(warningResult.Applied, warningResult.RejectionReason);
        Assert.True(clearResult.Applied, clearResult.RejectionReason);
        Assert.Contains(sink.Records, record =>
            record.Type == "TurnAroundWarning" &&
            Field(record, "departureFlight") == "TW4102");
        Assert.Contains(sink.Records, record =>
            record.Type == "TurnAroundWarningCleared" &&
            Field(record, "departureFlight") == "TW4102" &&
            Field(record, "slot") == "06:40");
    }

    [Fact]
    public void StandOverlapResolvedProvidesClearEventForWarningCenter()
    {
        var scenario = CreateStandOverlapScenario();
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(4102), scenario, sink);

        simulation.AdvanceBy(TimeSpan.FromMinutes(56));
        simulation.AdvanceBy(TimeSpan.FromMinutes(9));
        var result = simulation.ReassignStand("AT4111", "G1");

        Assert.True(result.Applied, result.RejectionReason);
        Assert.Contains(sink.Records, record =>
            record.Type == "StandOverlapMaterialized" &&
            Field(record, "arrivalFlight") == "AT4111");
        Assert.Contains(sink.Records, record =>
            record.Type == "StandOverlapResolved" &&
            Field(record, "arrivalFlight") == "AT4111" &&
            Field(record, "assignedStand") == "G1");
    }

    private static AirportScenario CreateTurnaroundScenario()
    {
        return new AirportScenario(
            "tkt-041-turnaround-warning-clear",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(9),
            new[]
            {
                new FlightRotationPlan(
                    "ROT-041-WARN",
                    "HL4101",
                    "TW4101",
                    "TW4102",
                    TimeSpan.FromHours(6),
                    TimeSpan.FromHours(6) + TimeSpan.FromMinutes(40),
                    35),
            });
    }

    private static AirportScenario CreateStandOverlapScenario()
    {
        return new AirportScenario(
            "tkt-041-stand-overlap-clear",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(9),
            new[]
            {
                new FlightRotationPlan(
                    "ROT-041-FIRST",
                    "HL4110",
                    "AT4101",
                    "AT4102",
                    TimeSpan.FromHours(6) + TimeSpan.FromMinutes(10),
                    TimeSpan.FromHours(6) + TimeSpan.FromMinutes(50),
                    35,
                    lateInboundTriggerTime: TimeSpan.FromHours(6) + TimeSpan.FromMinutes(5),
                    lateInboundDelayMinutes: 15,
                    lateInboundReason: "StandOverlap"),
                new FlightRotationPlan(
                    "ROT-041-SECOND",
                    "HL4111",
                    "AT4111",
                    "AT4112",
                    TimeSpan.FromHours(6) + TimeSpan.FromMinutes(55),
                    TimeSpan.FromHours(7) + TimeSpan.FromMinutes(35),
                    35,
                    aircraftTypeId: "B738"),
            },
            new[]
            {
                new StandDefinition("G1", StandType.ContactSingle),
            },
            new[]
            {
                new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35),
            });
    }

    private static string? Field(SimEventRecord record, string name)
    {
        return record.Fields.FirstOrDefault(field => string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase))?.ToDisplayString();
    }
}
