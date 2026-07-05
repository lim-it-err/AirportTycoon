using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt030GmpDay1DistributionTests
{
    private static readonly TimeSpan TwoHours = TimeSpan.FromHours(2);

    [Fact]
    public void GmpDayOneAddsAfternoonAndEveningRotationsWithoutTwoHourGap()
    {
        var scenario = LoadGmpDayOne();
        var rotations = scenario.Rotations.OrderBy(rotation => rotation.ArrivalSlotTime).ToArray();
        var addedAfternoonRotations = rotations
            .Where(rotation => rotation.ArrivalSlotTime >= TimeSpan.FromHours(14) &&
                               rotation.ArrivalSlotTime < TimeSpan.FromHours(21))
            .ToArray();

        Assert.Equal(29, scenario.Rotations.Count);
        Assert.InRange(addedAfternoonRotations.Length, 8, 10);
        Assert.Contains(addedAfternoonRotations, rotation =>
            rotation.LateInboundTriggerTime.HasValue &&
            rotation.LateInboundDelayMinutes > 0);

        for (var index = 1; index < rotations.Length; index++)
        {
            var gap = rotations[index].ArrivalSlotTime - rotations[index - 1].ArrivalSlotTime;
            Assert.True(
                gap < TwoHours,
                $"{rotations[index - 1].ArrivalFlightNumber}({rotations[index - 1].ArrivalSlotTime:hh\\:mm}) -> {rotations[index].ArrivalFlightNumber}({rotations[index].ArrivalSlotTime:hh\\:mm}) gap {gap:hh\\:mm}");
        }
    }

    [Fact]
    public void GmpDayOneUpdatedDistributionKeepsStandPlanDeterministic()
    {
        var scenario = LoadGmpDayOne();
        var firstRun = RunScenario(scenario);
        var secondRun = RunScenario(scenario);

        Assert.Equal(firstRun, secondRun);
    }

    private static AirportScenario LoadGmpDayOne()
    {
        return ReplayScenarioLoader.Load(Path.Combine(FindRepositoryRoot(), "data", "scenarios", "gmp-day1.json"));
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
}
