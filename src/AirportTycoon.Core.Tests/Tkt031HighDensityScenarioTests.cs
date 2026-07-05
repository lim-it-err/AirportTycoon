using System.Diagnostics;
using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt031HighDensityScenarioTests
{
    private static readonly TimeSpan Buffer = TimeSpan.FromMinutes(5);

    [Fact]
    public void GmpDayTwoHasHighDensityShapeAndStandMix()
    {
        var scenario = LoadGmpDayTwo();

        Assert.Equal(50, scenario.Rotations.Count);
        Assert.Equal(9, scenario.Stands.Count);
        Assert.Equal(5, scenario.Stands.Count(stand => stand.Type == StandType.ContactSingle));
        Assert.Equal(1, scenario.Stands.Count(stand => stand.Type == StandType.ContactDouble));
        Assert.Equal(3, scenario.Stands.Count(stand => stand.Type == StandType.Remote));
        Assert.Equal(20, CountArrivalsBetween(scenario, "06:00", "09:20"));
        Assert.Equal(10, CountArrivalsBetween(scenario, "11:00", "12:40"));
        Assert.Equal(16, CountArrivalsBetween(scenario, "17:00", "19:40"));
        Assert.Equal(4, CountArrivalsBetween(scenario, "21:20", "22:00"));
        Assert.All(scenario.Rotations, rotation => Assert.InRange(rotation.RandomArrivalDelayMaxMinutes, 5, 14));
        Assert.True(scenario.Rotations.Count(rotation => rotation.LateInboundTriggerTime.HasValue) >= 4);
    }

    [Fact]
    public void GmpDayTwoPlannedStandAssignmentsDoNotOverlapByStand()
    {
        var scenario = LoadGmpDayTwo();
        var simulation = new M0Simulation(
            new ManualSimClock(scenario.StartTime),
            new SeededRng(20260705),
            scenario,
            new InMemorySimEventSink());

        AssertNoStandPlanOverlaps(simulation.GetBoardSnapshot());
    }

    [Fact]
    public void GmpDayTwoFastForwardRemainsDeterministicWithinFrameBudget()
    {
        var scenario = LoadGmpDayTwo();
        var stopwatch = Stopwatch.StartNew();

        var firstRun = RunScenario(scenario);
        var secondRun = RunScenario(scenario);

        stopwatch.Stop();
        Assert.Equal(firstRun, secondRun);
        Assert.Contains(firstRun, line => line.Contains("\"type\":\"SimulationFinished\""));
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"gmp-day2 two-run fast-forward took {stopwatch.Elapsed}.");
    }

    private static int CountArrivalsBetween(AirportScenario scenario, string start, string end)
    {
        var startTime = TimeSpan.ParseExact(start, @"hh\:mm", null);
        var endTime = TimeSpan.ParseExact(end, @"hh\:mm", null);
        return scenario.Rotations.Count(rotation => rotation.ArrivalSlotTime >= startTime && rotation.ArrivalSlotTime < endTime);
    }

    private static AirportScenario LoadGmpDayTwo()
    {
        return ReplayScenarioLoader.Load(Path.Combine(FindRepositoryRoot(), "data", "scenarios", "gmp-day2.json"));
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

    private static void AssertNoStandPlanOverlaps(BoardSnapshot snapshot)
    {
        foreach (var group in snapshot.StandAllocations.GroupBy(allocation => allocation.StandId))
        {
            var windows = group
                .OrderBy(allocation => allocation.OccupiedFromTime)
                .Select(allocation => new
                {
                    allocation.DepartureFlightNumber,
                    Start = allocation.OccupiedFromTime,
                    End = allocation.OccupiedUntilTime + Buffer,
                })
                .ToArray();

            for (var index = 1; index < windows.Length; index++)
            {
                Assert.True(
                    windows[index - 1].End <= windows[index].Start,
                    $"{group.Key}: {windows[index - 1].DepartureFlightNumber} overlaps {windows[index].DepartureFlightNumber}");
            }
        }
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
