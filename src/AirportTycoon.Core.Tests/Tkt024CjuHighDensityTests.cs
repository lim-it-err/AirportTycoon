using System.Diagnostics;
using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt024CjuHighDensityTests
{
    [Fact]
    public void CjuLayoutMatchesSingleRunwayAndStandMix()
    {
        var scenario = LoadCjuDayOne();
        var layout = AirportLayoutLoader.Load(Path.Combine(FindRepositoryRoot(), "data", "airports", "cju-layout.json"), scenario);

        Assert.Equal("CJU", layout.AirportId);
        Assert.Single(layout.Runways);
        Assert.Equal("RWY07", layout.Runways[0].RunwayId);
        Assert.Equal(12, scenario.Stands.Count);
        Assert.Equal(7, scenario.Stands.Count(stand => stand.Type == StandType.ContactSingle));
        Assert.Equal(1, scenario.Stands.Count(stand => stand.Type == StandType.ContactDouble));
        Assert.Equal(4, scenario.Stands.Count(stand => stand.Type == StandType.Remote));
        Assert.All(scenario.Stands, stand => Assert.NotNull(layout.GetStandNode(stand.StandId)));
    }

    [Fact]
    public void CjuDayOneHasTwoHundredFlightStressShapeAndDisruptions()
    {
        var scenario = LoadCjuDayOne();

        Assert.Equal(100, scenario.Rotations.Count);
        Assert.Equal(200, scenario.Rotations.Count * 2);
        Assert.Equal(10, CountArrivalsBetween(scenario, "06:00", "07:00"));
        Assert.Equal(90, CountArrivalsBetween(scenario, "07:00", "22:00"));
        Assert.Equal(10, MaxHourlyArrivals(scenario));
        Assert.Equal(TimeSpan.FromMinutes(5), MinimumArrivalInterval(scenario));
        Assert.True(scenario.RunwayCapacityProfiles.Count >= 2);
        Assert.Contains(scenario.RunwayCapacityProfiles, profile => profile.Reason == "JejuGust" && profile.CapacityPerHour == 8);
        Assert.True(scenario.Rotations.Count(rotation => rotation.LateInboundTriggerTime.HasValue) >= 10);
    }

    [Fact]
    public void CjuDayOneFastForwardRemainsDeterministicWithinFrameBudget()
    {
        var scenario = LoadCjuDayOne();
        var stopwatch = Stopwatch.StartNew();

        var firstRun = RunScenario(scenario);
        var secondRun = RunScenario(scenario);

        stopwatch.Stop();
        Assert.Equal(firstRun, secondRun);
        Assert.Contains(firstRun, line => line.Contains("\"type\":\"SimulationFinished\""));
        Assert.True(firstRun.Count > 1000, $"expected thousands-scale event stream, got {firstRun.Count}");
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"cju-day1 two-run fast-forward took {stopwatch.Elapsed}.");
    }

    [Fact]
    public void ScenarioSelectorCanBootCjuSessionAndBuildDenseBoardSnapshot()
    {
        using var temp = new TempWorkspace();
        var scenarioPath = Path.Combine(FindRepositoryRoot(), "data", "scenarios", "cju-day1.json");
        using var session = new GameSimulationSession(new GameSimulationSessionOptions(
            scenarioPath,
            Path.Combine(temp.Root, "sim.jsonl"),
            Path.Combine(temp.Root, "replay.json"),
            "res://Main.tscn",
            "0.5.0-dev",
            seed: 20260705,
            initialSpeed: SimulationSpeed.SixteenX));

        var snapshot = session.GetBoardSnapshot();

        Assert.Equal("cju-day1", snapshot.ScenarioId);
        Assert.Equal("RWY07", snapshot.RunwayId);
        Assert.Equal(200, snapshot.Flights.Count);
        Assert.Equal(12, snapshot.Stands.Count);
    }

    private static int CountArrivalsBetween(AirportScenario scenario, string start, string end)
    {
        var startTime = TimeSpan.ParseExact(start, @"hh\:mm", null);
        var endTime = TimeSpan.ParseExact(end, @"hh\:mm", null);
        return scenario.Rotations.Count(rotation => rotation.ArrivalSlotTime >= startTime && rotation.ArrivalSlotTime < endTime);
    }

    private static TimeSpan MinimumArrivalInterval(AirportScenario scenario)
    {
        var arrivals = scenario.Rotations
            .Select(rotation => rotation.ArrivalSlotTime)
            .OrderBy(time => time)
            .ToArray();

        return arrivals
            .Zip(arrivals.Skip(1), (left, right) => right - left)
            .Where(delta => delta > TimeSpan.Zero)
            .Min();
    }

    private static int MaxHourlyArrivals(AirportScenario scenario)
    {
        return scenario.Rotations
            .GroupBy(rotation => (int)Math.Floor(rotation.ArrivalSlotTime.TotalHours))
            .Max(group => group.Count());
    }

    private static AirportScenario LoadCjuDayOne()
    {
        return ReplayScenarioLoader.Load(Path.Combine(FindRepositoryRoot(), "data", "scenarios", "cju-day1.json"));
    }

    private static IReadOnlyList<string> RunScenario(AirportScenario scenario)
    {
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(
            new ManualSimClock(scenario.StartTime),
            new SeededRng(20260705),
            scenario,
            sink);

        simulation.Run(SimulationSpeed.SixteenX);
        return sink.JsonLines;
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

    private sealed class TempWorkspace : IDisposable
    {
        public TempWorkspace()
        {
            Root = Path.Combine(Path.GetTempPath(), "airporttycoon-tkt024-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
        }

        public string Root { get; }

        public void Dispose()
        {
            if (Directory.Exists(Root))
            {
                Directory.Delete(Root, recursive: true);
            }
        }
    }
}
