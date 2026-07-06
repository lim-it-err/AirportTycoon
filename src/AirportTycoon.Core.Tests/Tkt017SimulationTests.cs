using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Simulation;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt017SimulationTests
{
    [Fact]
    public void SatisfactionBreakdownUsesDefaultLoadFactorAndRemotePenalty()
    {
        var scenario = new AirportScenario(
            "pax-remote-penalty",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(8),
            new[]
            {
                new FlightRotationPlan("ROT-1701", "HL1701", "AT1701", "AT1702", TimeSpan.FromHours(6), TimeSpan.FromHours(6.5), 35, aircraftTypeId: "B738"),
            },
            new[]
            {
                new StandDefinition("R1", StandType.Remote),
            },
            new[]
            {
                new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35),
            });

        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(17), scenario, sink);

        simulation.Run(SimulationSpeed.OneX);

        Assert.Contains(sink.JsonLines, line =>
            line.Contains("\"type\":\"PassengerPhaseChanged\"") &&
            line.Contains("\"flight\":\"AT1701\"") &&
            line.Contains("\"phase\":\"onboard-arrival\"") &&
            line.Contains("\"passengers\":161"));

        Assert.Contains(sink.JsonLines, line =>
            line.Contains("\"type\":\"SatisfactionChanged\"") &&
            line.Contains("\"flight\":\"AT1702\"") &&
            line.Contains("\"passengers\":161") &&
            line.Contains("\"delayMin\":15") &&
            line.Contains("\"delayPenalty\":3") &&
            line.Contains("\"remotePenalty\":3") &&
            line.Contains("\"standType\":\"remote\""));
    }

    [Fact]
    public void GateShortageAccumulatesOnboardWaitAndHeavierPenalty()
    {
        var scenario = new AirportScenario(
            "pax-onboard-wait",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(9),
            new[]
            {
                new FlightRotationPlan("ROT-1711", "HL1711", "AT1711", "AT1712", TimeSpan.FromHours(6), TimeSpan.FromHours(7), 35, aircraftTypeId: "B738"),
                new FlightRotationPlan("ROT-1712", "HL1712", "AT1721", "AT1722", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(5), TimeSpan.FromHours(7) + TimeSpan.FromMinutes(5), 35, aircraftTypeId: "B738"),
            },
            new[]
            {
                new StandDefinition("G1", StandType.ContactSingle),
            },
            new[]
            {
                new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35),
            });

        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(23), scenario, sink);

        simulation.Run(SimulationSpeed.OneX);

        Assert.Contains(sink.JsonLines, line =>
            line.Contains("\"type\":\"PassengerPhaseChanged\"") &&
            line.Contains("\"flight\":\"AT1721\"") &&
            line.Contains("\"phase\":\"onboard-arrival\""));
        Assert.Contains(sink.JsonLines, line =>
            line.Contains("\"type\":\"PassengerPhaseChanged\"") &&
            line.Contains("\"flight\":\"AT1721\"") &&
            line.Contains("\"phase\":\"deplaning\""));

        Assert.Contains(sink.JsonLines, line =>
            line.Contains("\"type\":\"SatisfactionChanged\"") &&
            line.Contains("\"flight\":\"AT1722\"") &&
            line.Contains("\"onboardWaitMin\":55") &&
            line.Contains("\"onboardWaitPenalty\":19") &&
            line.Contains("\"delayMin\":30") &&
            line.Contains("\"delayPenalty\":6"));
    }

    [Fact]
    public void PassengerModelRemainsDeterministicWithSameSeed()
    {
        var scenario = new AirportScenario(
            "pax-deterministic",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(8),
            new[]
            {
                new FlightRotationPlan("ROT-1721", "HL1721", "AT1731", "AT1732", TimeSpan.FromHours(6), TimeSpan.FromHours(6.5), 35, randomArrivalDelayMaxMinutes: 7, aircraftTypeId: "A321"),
                new FlightRotationPlan("ROT-1722", "HL1722", "AT1741", "AT1742", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(10), TimeSpan.FromHours(7), 35, randomArrivalDelayMaxMinutes: 9, aircraftTypeId: "A321"),
            },
            new[]
            {
                new StandDefinition("G1", StandType.ContactSingle),
                new StandDefinition("R1", StandType.Remote),
            },
            new[]
            {
                new AircraftTypeDefinition("A321", AircraftSizeClass.Narrow, 220, 35),
            });

        var firstRun = RunScenario(scenario, 20260705);
        var secondRun = RunScenario(scenario, 20260705);

        Assert.Equal(firstRun, secondRun);
        Assert.Contains(firstRun, line => line.Contains("\"type\":\"PassengerPhaseChanged\""));
        Assert.Contains(firstRun, line => line.Contains("\"type\":\"SatisfactionChanged\""));
    }

    private static IReadOnlyList<string> RunScenario(AirportScenario scenario, int seed)
    {
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(
            new ManualSimClock(scenario.StartTime),
            new SeededRng(seed),
            scenario,
            sink);

        simulation.Run(SimulationSpeed.OneX);
        return sink.JsonLines;
    }
}
