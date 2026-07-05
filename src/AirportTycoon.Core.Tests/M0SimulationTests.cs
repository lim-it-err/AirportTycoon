using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class M0SimulationTests
{
    [Fact]
    public void BasicScenarioFastForwardCompletesWithoutExceptions()
    {
        var scenarioPath = Path.Combine(FindRepositoryRoot(), "data", "scenarios", "m0-basic.json");
        var scenario = ReplayScenarioLoader.Load(scenarioPath);
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(
            new ManualSimClock(scenario.StartTime),
            new SeededRng(20260705),
            scenario,
            sink);

        simulation.Run(SimulationSpeed.SixteenX);

        var departedCount = sink.Records.Count(record => record.Type == "AircraftDeparted");
        Assert.Equal(10, departedCount);
        Assert.Contains(sink.Records, record => record.Type == "SimulationFinished");
    }

    [Fact]
    public void LateArrivalTriggersTurnaroundWarningAndDelayedDeparture()
    {
        var scenario = new AirportScenario(
            "turnaround-warning",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(9),
            new[]
            {
                new FlightRotationPlan(
                    "ROT-LATE-001",
                    "HL2001",
                    "AT2001",
                    "AT2002",
                    TimeSpan.FromHours(6),
                    TimeSpan.FromHours(6.5),
                    minimumTurnaroundMinutes: 35,
                    plannedArrivalDelayMinutes: 20),
            });

        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(
            new ManualSimClock(scenario.StartTime),
            new SeededRng(7),
            scenario,
            sink);

        simulation.Run(SimulationSpeed.OneX);

        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"TurnAroundWarning\""));
        Assert.Contains(sink.JsonLines, line => line.Contains("\"minimumTurnaroundMin\":35"));
        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"AircraftDeparted\"") && line.Contains("\"t\":\"06:55:00\""));
    }

    [Fact]
    public void MissingDepartureSlotProducesTaxiHold()
    {
        var scenario = new AirportScenario(
            "missing-slot",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(8),
            new[]
            {
                new FlightRotationPlan(
                    "ROT-HOLD-001",
                    "HL3001",
                    "AT3001",
                    "AT3002",
                    TimeSpan.FromHours(6),
                    departureSlotTime: null,
                    minimumTurnaroundMinutes: 35),
            });

        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(
            new ManualSimClock(scenario.StartTime),
            new SeededRng(99),
            scenario,
            sink);

        simulation.Run(SimulationSpeed.OneX);

        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"TaxiHold\"") && line.Contains("\"reason\":\"NoDepartureSlot\""));
    }

    [Fact]
    public void ReassignSlotUpdatesDepartureTime()
    {
        var scenario = new AirportScenario(
            "reassign",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(8),
            new[]
            {
                new FlightRotationPlan(
                    "ROT-RE-001",
                    "HL4001",
                    "AT4001",
                    "AT4002",
                    TimeSpan.FromHours(6),
                    TimeSpan.FromHours(7),
                    minimumTurnaroundMinutes: 35),
            });

        var sink = new InMemorySimEventSink();
        var clock = new ManualSimClock(scenario.StartTime);
        var simulation = new M0Simulation(clock, new SeededRng(1), scenario, sink);

        var result = simulation.ReassignSlot("AT4002", TimeSpan.FromHours(7.5));
        simulation.Run(SimulationSpeed.OneX);

        Assert.True(result.Applied);
        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"SlotReassigned\"") && line.Contains("\"slot\":\"07:30\""));
        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"AircraftDeparted\"") && line.Contains("\"slot\":\"07:30\""));
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AirportTycoon.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("저장소 루트를 찾지 못했습니다.");
    }
}
