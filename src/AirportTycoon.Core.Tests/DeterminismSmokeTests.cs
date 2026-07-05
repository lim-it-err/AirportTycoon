using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Simulation;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class DeterminismSmokeTests
{
    [Fact]
    public void SameSeedProducesIdenticalEventStream()
    {
        var firstRun = RunSimulation(20260705);
        var secondRun = RunSimulation(20260705);

        Assert.Equal(firstRun, secondRun);
    }

    [Fact]
    public void DifferentSeedProducesDifferentEventStream()
    {
        var firstRun = RunSimulation(20260705);
        var secondRun = RunSimulation(20260706);

        Assert.NotEqual(firstRun, secondRun);
    }

    private static IReadOnlyList<string> RunSimulation(int seed)
    {
        var scenario = new AirportScenario(
            "determinism",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(10),
            new[]
            {
                new FlightRotationPlan(
                    "ROT-DET-001",
                    "HL5001",
                    "AT5001",
                    "AT5002",
                    TimeSpan.FromHours(6.5),
                    TimeSpan.FromHours(7.25),
                    minimumTurnaroundMinutes: 35,
                    randomArrivalDelayMaxMinutes: 20,
                    lateInboundTriggerTime: TimeSpan.FromHours(6) + TimeSpan.FromMinutes(10),
                    lateInboundDelayMinutes: 15,
                    lateInboundReason: "LateInbound"),
                new FlightRotationPlan(
                    "ROT-DET-002",
                    "HL5002",
                    "AT5003",
                    "AT5004",
                    TimeSpan.FromHours(7.5),
                    TimeSpan.FromHours(8.25),
                    minimumTurnaroundMinutes: 35,
                    randomArrivalDelayMaxMinutes: 15),
            });
        var clock = new ManualSimClock(scenario.StartTime);
        var rng = new SeededRng(seed);
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(clock, rng, scenario, sink);

        simulation.Run(SimulationSpeed.OneX);

        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"DelayInjected\""));

        return sink.JsonLines;
    }
}
