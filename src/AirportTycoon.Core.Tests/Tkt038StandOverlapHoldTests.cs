using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Simulation;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt038StandOverlapHoldTests
{
    [Fact]
    public void MaterializedStandOverlapHoldsArrivalUntilManualStandAssignment()
    {
        var scenario = CreateOverlapScenario();
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(3801), scenario, sink);

        simulation.AdvanceBy(TimeSpan.FromMinutes(56));

        Assert.Contains(sink.Records, record =>
            record.Type == "StandOverlapMaterialized" &&
            GetField(record, "level") == "WARN" &&
            GetField(record, "arrivalFlight") == "AT3811" &&
            GetField(record, "stand") == "G1");
        Assert.Contains(sink.Records, record =>
            record.Type == "TaxiHold" &&
            GetField(record, "flight") == "AT3811" &&
            GetField(record, "reason") == "StandOverlapMaterialized");
        Assert.Contains(simulation.GetBoardSnapshot().WaitingFlights, flight =>
            flight.ArrivalFlightNumber == "AT3811" &&
            flight.WaitingReason == "게이트 대기");

        simulation.AdvanceBy(TimeSpan.FromMinutes(9));

        Assert.Contains(simulation.GetBoardSnapshot().WaitingFlights, flight => flight.ArrivalFlightNumber == "AT3811");
        Assert.DoesNotContain(sink.Records, record =>
            record.Type == "StandAssigned" &&
            GetField(record, "arrivalFlight") == "AT3811" &&
            GetField(record, "mode") == "Automatic");

        var result = simulation.ReassignStand("AT3811", "G1");

        Assert.True(result.Applied);
        Assert.DoesNotContain(simulation.GetBoardSnapshot().WaitingFlights, flight => flight.ArrivalFlightNumber == "AT3811");
        Assert.Contains(sink.Records, record =>
            record.Type == "StandOverlapResolved" &&
            GetField(record, "arrivalFlight") == "AT3811" &&
            GetField(record, "assignedStand") == "G1" &&
            GetField(record, "resolvedAt") == "07:05");
    }

    [Fact]
    public void OverlapHoldAccumulatesOnboardWaitSatisfactionPenalty()
    {
        var scenario = CreateOverlapScenario();
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(3802), scenario, sink);

        simulation.AdvanceBy(TimeSpan.FromMinutes(56));
        simulation.AdvanceBy(TimeSpan.FromMinutes(9));
        _ = simulation.ReassignStand("AT3811", "G1");
        simulation.Run(SimulationSpeed.OneX);

        Assert.Contains(sink.Records, record =>
            record.Type == "SatisfactionChanged" &&
            GetField(record, "flight") == "AT3812" &&
            GetInt(record, "onboardWaitMin") >= 10 &&
            GetInt(record, "onboardWaitPenalty") > 0);
    }

    [Fact]
    public void StandOverlapHoldFlowIsDeterministic()
    {
        var first = RunSignature(3803);
        var second = RunSignature(3803);

        Assert.Equal(first, second);
    }

    private static IReadOnlyList<string> RunSignature(int seed)
    {
        var scenario = CreateOverlapScenario();
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(seed), scenario, sink);

        simulation.AdvanceBy(TimeSpan.FromMinutes(56));
        simulation.AdvanceBy(TimeSpan.FromMinutes(9));
        _ = simulation.ReassignStand("AT3811", "G1");
        simulation.Run(SimulationSpeed.OneX);

        return sink.JsonLines;
    }

    private static AirportScenario CreateOverlapScenario()
    {
        return new AirportScenario(
            "tkt-038-stand-overlap-hold",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(9),
            new[]
            {
                new FlightRotationPlan(
                    "ROT-038-FIRST",
                    "HL3801",
                    "AT3801",
                    "AT3802",
                    TimeSpan.FromHours(6) + TimeSpan.FromMinutes(10),
                    TimeSpan.FromHours(6) + TimeSpan.FromMinutes(50),
                    35,
                    lateInboundTriggerTime: TimeSpan.FromHours(6) + TimeSpan.FromMinutes(5),
                    lateInboundDelayMinutes: 15,
                    lateInboundReason: "StandOverlap"),
                new FlightRotationPlan(
                    "ROT-038-SECOND",
                    "HL3802",
                    "AT3811",
                    "AT3812",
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

    private static string? GetField(SimEventRecord record, string name)
    {
        return record.Fields.FirstOrDefault(field => string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase))?.ToDisplayString();
    }

    private static int GetInt(SimEventRecord record, string name)
    {
        var value = GetField(record, name);
        return int.TryParse(value, out var parsed) ? parsed : 0;
    }
}
