using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt064CurfewRuleTests
{
    [Fact]
    public void LoaderDefaultsGmpCurfewAndLeavesCjuWithoutCurfew()
    {
        var gmp = ReplayScenarioLoader.Load(ScenarioPath("gmp-chuseok"));
        var cju = ReplayScenarioLoader.Load(ScenarioPath("cju-fieldtrip"));

        Assert.Equal(new TimeSpan(23, 0, 0), gmp.CurfewTime);
        Assert.Null(cju.CurfewTime);
    }

    [Fact]
    public void DepartureSlotAfterCurfewIsRejectedAtAssignmentBoundary()
    {
        var scenario = BuildSingleRotationScenario(
            startTime: new TimeSpan(22, 30, 0),
            endTime: new TimeSpan(23, 10, 0),
            curfewTime: new TimeSpan(23, 0, 0),
            arrivalSlot: new TimeSpan(22, 30, 0),
            departureSlot: new TimeSpan(22, 55, 0),
            minimumTurnaroundMinutes: 5);
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(1), scenario, sink);

        var boundary = simulation.PreviewReassign("KE1002", new TimeSpan(23, 0, 0));
        var afterCurfew = simulation.PreviewReassign("KE1002", new TimeSpan(23, 5, 0));

        Assert.True(boundary.CanApply);
        Assert.False(afterCurfew.CanApply);
        Assert.Contains("커퓨 초과", afterCurfew.RejectionReason, StringComparison.Ordinal);
    }

    [Fact]
    public void ActualDepartureAfterCurfewEmitsViolationEvent()
    {
        var scenario = BuildSingleRotationScenario(
            startTime: new TimeSpan(22, 45, 0),
            endTime: new TimeSpan(23, 10, 0),
            curfewTime: new TimeSpan(23, 0, 0),
            arrivalSlot: new TimeSpan(22, 45, 0),
            departureSlot: new TimeSpan(23, 0, 0),
            minimumTurnaroundMinutes: 20);
        var records = RunScenario(scenario, seed: 42);

        var violation = Assert.Single(records.Where(record => record.Type == "CurfewViolation"));
        Assert.Equal("ERROR", Field(violation, "level"));
        Assert.Equal("KE1002", Field(violation, "flight"));
        Assert.Equal("23:00", Field(violation, "curfewTime"));
        Assert.True(int.Parse(Field(violation, "exceededMinutes")!) > 0);
    }

    [Fact]
    public void DaySummaryIncludesCurfewViolationIncidentAndPenalty()
    {
        var baseLines = new[]
        {
            "{\"t\":\"23:05:00\",\"seq\":1,\"type\":\"SlotAssigned\",\"flight\":\"KE1002\",\"runway\":\"RWY14L\",\"slot\":\"23:00\",\"operation\":\"Departure\"}",
            "{\"t\":\"23:05:00\",\"seq\":2,\"type\":\"AircraftDeparted\",\"flight\":\"KE1002\",\"aircraft\":\"HL001\",\"runway\":\"RWY14L\",\"slot\":\"23:00\",\"sizeClass\":\"Narrow\"}",
            "{\"t\":\"23:05:00\",\"seq\":3,\"type\":\"SatisfactionChanged\",\"flight\":\"KE1002\",\"passengers\":100,\"score\":92,\"delayMin\":5,\"delayPenalty\":1,\"onboardWaitMin\":0,\"onboardWaitPenalty\":0,\"remotePenalty\":0,\"standType\":\"contact-single\"}",
        };
        var violationLines = baseLines.Append(
            "{\"t\":\"23:05:00\",\"seq\":4,\"type\":\"CurfewViolation\",\"level\":\"ERROR\",\"flight\":\"KE1002\",\"curfewTime\":\"23:00\",\"actualDeparture\":\"23:05\",\"exceededMinutes\":5,\"reputationDelta\":-10,\"reason\":\"커퓨 초과\"}");
        var aggregator = new DaySummaryAggregator();

        var withoutViolation = aggregator.AggregateLines(baseLines);
        var withViolation = aggregator.AggregateLines(violationLines);

        Assert.Equal(1, withViolation.CurfewViolationCount);
        Assert.Contains(withViolation.Incidents, incident => incident.Title.Contains("CurfewViolation", StringComparison.Ordinal));
        Assert.True(withViolation.Revenue < withoutViolation.Revenue);
        Assert.True(withViolation.ReputationScore < withoutViolation.ReputationScore);
    }

    [Fact]
    public void GmpChuseokProducesDeterministicCurfewViolation()
    {
        var scenario = ReplayScenarioLoader.Load(ScenarioPath("gmp-chuseok"));
        var first = RunScenario(scenario, seed: 20260709, speed: SimulationSpeed.SixteenX);
        var second = RunScenario(scenario, seed: 20260709, speed: SimulationSpeed.SixteenX);

        Assert.Equal(first.Select(record => record.ToJsonLine()), second.Select(record => record.ToJsonLine()));
        Assert.Contains(first, record => record.Type == "CurfewViolation");
    }

    private static AirportScenario BuildSingleRotationScenario(
        TimeSpan startTime,
        TimeSpan endTime,
        TimeSpan curfewTime,
        TimeSpan arrivalSlot,
        TimeSpan departureSlot,
        int minimumTurnaroundMinutes)
    {
        return new AirportScenario(
            "tkt-064-curfew",
            "RWY14L",
            startTime,
            endTime,
            new[]
            {
                new FlightRotationPlan(
                    "R1",
                    "HL001",
                    "KE1001",
                    "KE1002",
                    arrivalSlot,
                    departureSlot,
                    minimumTurnaroundMinutes),
            },
            curfewTime: curfewTime);
    }

    private static IReadOnlyList<SimEventRecord> RunScenario(AirportScenario scenario, int seed, SimulationSpeed speed = SimulationSpeed.OneX)
    {
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(seed), scenario, sink);
        simulation.Run(speed);
        return sink.Records;
    }

    private static string? Field(SimEventRecord record, string key)
    {
        return record.Fields.FirstOrDefault(field => field.Name == key)?.ToDisplayString();
    }

    private static string ScenarioPath(string scenarioId)
    {
        return Path.Combine(FindRepositoryRoot(), "data", "scenarios", $"{scenarioId}.json");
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
