using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt022RunwayDisruptionTests
{
    [Fact]
    public void ScenarioLoaderParsesRunwayDisruptionDefinitions()
    {
        var scenario = ReplayScenarioLoader.Load(Path.Combine(FindRepositoryRoot(), "data", "scenarios", "tkt-022-disruptions.json"));

        Assert.Single(scenario.RunwayCapacityProfiles);
        Assert.Equal(8, scenario.RunwayCapacityProfiles[0].CapacityPerHour);
        Assert.Single(scenario.RunwayClosures);
        Assert.Equal("Drone", scenario.RunwayClosures[0].Reason);
        Assert.Single(scenario.GroundStops);
        Assert.Equal("PUS", scenario.GroundStops[0].Origin);
    }

    [Fact]
    public void CapacityForecastAndClosurePushArrivalThenEmitRecoveryWave()
    {
        var sink = new InMemorySimEventSink();
        var scenario = new AirportScenario(
            "closure-wave",
            "RWY14R",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(7),
            new[]
            {
                new FlightRotationPlan("ROT-2201", "HL2201", "KE2201", "KE2202", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(10), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(45), 35),
            },
            runwayCapacityProfiles: new[]
            {
                new RunwayCapacityProfile(TimeSpan.FromHours(6) + TimeSpan.FromMinutes(10), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(30), 8, forecastLeadMinutes: 10, reason: "LowVisibility"),
            },
            runwayClosures: new[]
            {
                new RunwayClosureWindow(TimeSpan.FromHours(6) + TimeSpan.FromMinutes(5), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(25), "Drone", diversionAfterMinutes: 45),
            });
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(2201), scenario, sink);

        simulation.Run(SimulationSpeed.OneX);

        Assert.Contains(sink.Records, record => record.Type == "CapacityForecast" && GetField(record, "reason") == "LowVisibility");
        Assert.Contains(sink.Records, record => record.Type == "RunwayClosed" && GetField(record, "reason") == "Drone");
        Assert.Contains(sink.Records, record => record.Type == "AirborneHolding" && GetField(record, "reason") == "RunwayClosed" && GetInt(record, "delayMin") == 20);
        Assert.Contains(sink.Records, record => record.Type == "RunwayReopened");
        Assert.Contains(sink.Records, record => record.Type == "RecoveryWave" && GetInt(record, "affectedFlights") >= 1);
        Assert.Contains(sink.Records, record => record.Type == "AircraftLanded" && GetField(record, "flight") == "KE2201" && GetInt(record, "delayMin") == 20);
    }

    [Fact]
    public void LongClosureDivertsArrivalAway()
    {
        var sink = new InMemorySimEventSink();
        var scenario = new AirportScenario(
            "closure-diversion",
            "RWY14R",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(7),
            new[]
            {
                new FlightRotationPlan("ROT-2211", "HL2211", "KE2211", "KE2212", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(10), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(45), 35),
            },
            runwayClosures: new[]
            {
                new RunwayClosureWindow(TimeSpan.FromHours(6), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(50), "Drone", diversionAfterMinutes: 30),
            });
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(2202), scenario, sink);

        simulation.Run(SimulationSpeed.OneX);

        Assert.Contains(sink.Records, record => record.Type == "DivertedAway" && GetField(record, "flight") == "KE2211");
        Assert.DoesNotContain(sink.Records, record => record.Type == "AircraftLanded" && GetField(record, "flight") == "KE2211");
    }

    [Fact]
    public void GroundStopPushesMatchingOriginArrivals()
    {
        var sink = new InMemorySimEventSink();
        var scenario = new AirportScenario(
            "ground-stop",
            "RWY14R",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(7),
            new[]
            {
                new FlightRotationPlan("ROT-2221", "HL2221", "PUS2201", "PUS2202", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(10), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(45), 35),
                new FlightRotationPlan("ROT-2222", "HL2222", "KE2221", "KE2222", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(20), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(55), 35),
            },
            groundStops: new[]
            {
                new GroundStopWindow(TimeSpan.FromHours(6), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(15), "PUS", 15, "CapacityExceeded"),
            });
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(2203), scenario, sink);

        simulation.Run(SimulationSpeed.OneX);

        Assert.Contains(sink.Records, record => record.Type == "GroundStop" && GetField(record, "origin") == "PUS");
        Assert.Contains(sink.Records, record => record.Type == "GroundStopDelayApplied" && GetField(record, "flight") == "PUS2201" && GetInt(record, "delayMin") == 15);
        Assert.Contains(sink.Records, record => record.Type == "AircraftLanded" && GetField(record, "flight") == "PUS2201" && GetInt(record, "delayMin") == 15);
        Assert.Contains(sink.Records, record => record.Type == "AircraftLanded" && GetField(record, "flight") == "KE2221" && GetInt(record, "delayMin") == 0);
        Assert.Contains(sink.Records, record => record.Type == "GroundStopReleased");
    }

    [Fact]
    public void RunwayDisruptionsRemainDeterministic()
    {
        var scenario = new AirportScenario(
            "disruption-determinism",
            "RWY14R",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(7),
            new[]
            {
                new FlightRotationPlan("ROT-2231", "HL2231", "PUS2231", "PUS2232", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(10), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(45), 35),
            },
            runwayClosures: new[]
            {
                new RunwayClosureWindow(TimeSpan.FromHours(6) + TimeSpan.FromMinutes(5), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(25), "Drone", diversionAfterMinutes: 45),
            },
            groundStops: new[]
            {
                new GroundStopWindow(TimeSpan.FromHours(6), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(15), "PUS", 10, "CapacityExceeded"),
            });

        var first = RunScenario(scenario);
        var second = RunScenario(scenario);

        Assert.Equal(first, second);
    }

    private static IReadOnlyList<string> RunScenario(AirportScenario scenario)
    {
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(2204), scenario, sink);
        simulation.Run(SimulationSpeed.OneX);
        return sink.JsonLines;
    }

    private static string? GetField(SimEventRecord record, string name)
    {
        return record.Fields.FirstOrDefault(field => string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase))?.ToDisplayString();
    }

    private static int GetInt(SimEventRecord record, string name)
    {
        var value = GetField(record, name);
        return value is null ? 0 : int.Parse(value);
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
