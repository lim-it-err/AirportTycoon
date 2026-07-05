using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt026StandPlanningTests
{
    private static readonly TimeSpan Buffer = TimeSpan.FromMinutes(5);

    [Fact]
    public void GmpDayOnePlannedStandAssignmentsDoNotOverlapByStand()
    {
        var scenario = ReplayScenarioLoader.Load(Path.Combine(FindRepositoryRoot(), "data", "scenarios", "gmp-day1.json"));
        var simulation = new M0Simulation(
            new ManualSimClock(scenario.StartTime),
            new SeededRng(20260705),
            scenario,
            new InMemorySimEventSink());

        var snapshot = simulation.GetBoardSnapshot();

        Assert.Equal(7, snapshot.Stands.Count);
        AssertNoStandPlanOverlaps(snapshot);
    }

    [Fact]
    public void PlannedStandAssignmentUsesFallbackStandAndLeavesHonestGapWhenAllOverlap()
    {
        var scenario = new AirportScenario(
            "planned-overlap-fallback",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(8),
            new[]
            {
                new FlightRotationPlan("ROT-2601", "HL2601", "AT2601", "AT2602", TimeSpan.FromHours(6), TimeSpan.FromHours(6.5), 35, aircraftTypeId: "B738"),
                new FlightRotationPlan("ROT-2602", "HL2602", "AT2611", "AT2612", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(10), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(50), 35, aircraftTypeId: "B738"),
                new FlightRotationPlan("ROT-2603", "HL2603", "AT2621", "AT2622", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(15), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(55), 35, aircraftTypeId: "B738"),
            },
            new[]
            {
                new StandDefinition("G1", StandType.ContactSingle),
                new StandDefinition("G2", StandType.ContactSingle),
            },
            new[]
            {
                new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35),
            });

        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(2601), scenario, sink);
        var snapshot = simulation.GetBoardSnapshot();

        Assert.Contains(snapshot.StandAllocations, allocation => allocation.StandId == "G1" && allocation.DepartureFlightNumber == "AT2602");
        Assert.Contains(snapshot.StandAllocations, allocation => allocation.StandId == "G2" && allocation.DepartureFlightNumber == "AT2612");
        Assert.DoesNotContain(snapshot.StandAllocations, allocation => allocation.DepartureFlightNumber == "AT2622");
        Assert.Equal(2, sink.Records.Count(record => record.Type == "StandAssigned" && GetField(record, "mode") == "Planned"));
        AssertNoStandPlanOverlaps(snapshot);
    }

    [Fact]
    public void ManualStandReassignRejectsPlannedOverlap()
    {
        var scenario = new AirportScenario(
            "manual-planned-overlap",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(8),
            new[]
            {
                new FlightRotationPlan("ROT-2611", "HL2611", "AT2631", "AT2632", TimeSpan.FromHours(6), TimeSpan.FromHours(6.5), 35, aircraftTypeId: "B738"),
                new FlightRotationPlan("ROT-2612", "HL2612", "AT2641", "AT2642", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(10), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(50), 35, aircraftTypeId: "B738"),
            },
            new[]
            {
                new StandDefinition("G1", StandType.ContactSingle),
                new StandDefinition("G2", StandType.ContactSingle),
            },
            new[]
            {
                new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35),
            });

        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(2602), scenario, sink);

        var result = simulation.ReassignStand("AT2642", "G1");

        Assert.False(result.Applied);
        Assert.Equal("PlannedOverlap", result.RejectionReason);
        Assert.Contains(sink.Records, record =>
            record.Type == "StandReassignRejected" &&
            GetField(record, "flight") == "AT2642" &&
            GetField(record, "reason") == "PlannedOverlap");
    }

    [Fact]
    public void LateInboundOverlapEmitsForecastWarningAndMarksBoard()
    {
        var scenario = new AirportScenario(
            "late-overlap-forecast",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(8),
            new[]
            {
                new FlightRotationPlan(
                    "ROT-2621",
                    "HL2621",
                    "AT2651",
                    "AT2652",
                    TimeSpan.FromHours(6),
                    TimeSpan.FromHours(6) + TimeSpan.FromMinutes(40),
                    35,
                    lateInboundTriggerTime: TimeSpan.FromHours(6) + TimeSpan.FromMinutes(5),
                    lateInboundDelayMinutes: 15,
                    lateInboundReason: "ForecastOverlap",
                    aircraftTypeId: "B738"),
                new FlightRotationPlan("ROT-2622", "HL2622", "AT2661", "AT2662", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(45), TimeSpan.FromHours(7) + TimeSpan.FromMinutes(25), 35, aircraftTypeId: "B738"),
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
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(2603), scenario, sink);

        simulation.AdvanceBy(TimeSpan.FromMinutes(6));
        var snapshot = simulation.GetBoardSnapshot();

        Assert.Contains(sink.Records, record =>
            record.Type == "StandOverlapForecast" &&
            GetField(record, "level") == "WARN" &&
            GetField(record, "stand") == "G1");
        Assert.Contains(snapshot.StandAllocations, allocation => allocation.HasOverlapForecast);
    }

    [Fact]
    public void StandPlanningOverlapChecksRemainDeterministic()
    {
        var scenario = ReplayScenarioLoader.Load(Path.Combine(FindRepositoryRoot(), "data", "scenarios", "gmp-day1.json"));

        var first = RunScenario(scenario);
        var second = RunScenario(scenario);

        Assert.Equal(first, second);
    }

    private static IReadOnlyList<string> RunScenario(AirportScenario scenario)
    {
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(
            new ManualSimClock(scenario.StartTime),
            new SeededRng(20260705),
            scenario,
            sink);

        simulation.Run(SimulationSpeed.OneX);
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

    private static string? GetField(SimEventRecord record, string name)
    {
        return record.Fields.FirstOrDefault(field => string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase))?.ToDisplayString();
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
