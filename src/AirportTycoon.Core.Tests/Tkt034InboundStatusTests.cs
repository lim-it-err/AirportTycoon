using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Simulation;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt034InboundStatusTests
{
    [Fact]
    public void SameAircraftReturnStartsScheduledThenBecomesEnRouteWithUpdatedEta()
    {
        var scenario = CreateScenario();
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(3401), scenario, sink);

        simulation.AdvanceBy(TimeSpan.Zero);
        var initialReturn = simulation.GetBoardSnapshot().Flights.Single(flight => flight.FlightNumber == "7C3403");

        Assert.Equal(InboundFlightStatus.Scheduled, initialReturn.InboundStatus);
        Assert.Equal("지연 +20m", initialReturn.InboundStatusText);
        Assert.Equal(TimeSpan.FromHours(8) + TimeSpan.FromMinutes(20), initialReturn.InboundEta);

        simulation.AdvanceBy(TimeSpan.FromHours(1));
        var enRouteReturn = simulation.GetBoardSnapshot().Flights.Single(flight => flight.FlightNumber == "7C3403");

        Assert.Equal(InboundFlightStatus.EnRoute, enRouteReturn.InboundStatus);
        Assert.Equal("지연 +20m", enRouteReturn.InboundStatusText);
        Assert.Equal(TimeSpan.FromHours(8) + TimeSpan.FromMinutes(20), enRouteReturn.InboundEta);
        Assert.Contains(sink.Records, record =>
            record.Type == "InboundStatusChanged" &&
            GetField(record, "flight") == "7C3403" &&
            GetField(record, "status") == "en-route" &&
            GetField(record, "eta") == "08:20");
    }

    [Fact]
    public void InboundStatusTransitionsToLanded()
    {
        var scenario = CreateScenario();
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(3402), scenario, sink);

        simulation.AdvanceBy(TimeSpan.FromHours(2) + TimeSpan.FromMinutes(25));
        var arrival = simulation.GetBoardSnapshot().Flights.Single(flight => flight.FlightNumber == "7C3403");

        Assert.Equal(InboundFlightStatus.Landed, arrival.InboundStatus);
        Assert.Equal("도착 완료", arrival.InboundStatusText);
        Assert.Contains(sink.Records, record =>
            record.Type == "InboundStatusChanged" &&
            GetField(record, "flight") == "7C3403" &&
            GetField(record, "status") == "landed");
    }

    [Fact]
    public void InboundStatusStreamIsDeterministic()
    {
        var first = RunSignature(3403);
        var second = RunSignature(3403);

        Assert.Equal(first, second);
    }

    private static IReadOnlyList<string> RunSignature(int seed)
    {
        var scenario = CreateScenario();
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(seed), scenario, sink);

        simulation.Run(SimulationSpeed.SixteenX);

        return sink.JsonLines.Where(line => line.Contains("\"type\":\"InboundStatusChanged\"")).ToArray();
    }

    private static AirportScenario CreateScenario()
    {
        return new AirportScenario(
            "tkt-034-inbound-status",
            "RWY14R",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(10),
            new[]
            {
                new FlightRotationPlan(
                    "ROT-034-1",
                    "HL3401",
                    "7C3401",
                    "7C3402",
                    TimeSpan.FromHours(6),
                    TimeSpan.FromHours(6) + TimeSpan.FromMinutes(30),
                    35,
                    aircraftTypeId: "B738"),
                new FlightRotationPlan(
                    "ROT-034-2",
                    "HL3401",
                    "7C3403",
                    "7C3404",
                    TimeSpan.FromHours(8),
                    TimeSpan.FromHours(8) + TimeSpan.FromMinutes(45),
                    35,
                    plannedArrivalDelayMinutes: 20,
                    aircraftTypeId: "B738"),
            },
            aircraftTypes: new[]
            {
                new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35),
            });
    }

    private static string? GetField(SimEventRecord record, string name)
    {
        return record.Fields.FirstOrDefault(field => string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase))?.ToDisplayString();
    }
}
