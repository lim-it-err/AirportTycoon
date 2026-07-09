using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt060ScriptedScenarioTests
{
    public static IEnumerable<object[]> ScenarioIds()
    {
        yield return new object[] { "gmp-fog" };
        yield return new object[] { "cju-typhoon" };
        yield return new object[] { "gmp-blizzard" };
    }

    [Theory]
    [MemberData(nameof(ScenarioIds))]
    public void ScriptedScenariosLoadAndFinishDeterministically(string scenarioId)
    {
        var scenario = LoadScenario(scenarioId);
        var first = RunScenario(scenario, seed: 20260705);
        var second = RunScenario(scenario, seed: 20260705);

        Assert.Equal(first.Select(record => record.ToJsonLine()), second.Select(record => record.ToJsonLine()));
        Assert.Contains(first, record => record.Type == "SimulationFinished");
    }

    [Fact]
    public void GmpFogHasMorningFogThreeStageShape()
    {
        var scenario = LoadScenario("gmp-fog");
        var records = RunScenario(scenario, seed: 20260705);

        Assert.Contains(scenario.RunwayCapacityProfiles, profile =>
            profile.StartTime == new TimeSpan(6, 0, 0) &&
            profile.EndTime == new TimeSpan(8, 30, 0) &&
            profile.CapacityPerHour == 6 &&
            profile.Reason == "MorningFog");
        Assert.Contains(records, record => record.Type == "CapacityForecast" && Field(record, "reason") == "MorningFog");
        Assert.Contains(records, record => record.Type == "RunwayCapacityChanged" && Field(record, "reason") == "MorningFog");
        Assert.Contains(records, record => record.Type == "GroundStopReleased" && Field(record, "reason") == "FogFlowControl");
    }

    [Fact]
    public void CjuTyphoonConcentratesAfternoonCapacityAndDiversions()
    {
        var scenario = LoadScenario("cju-typhoon");
        var records = RunScenario(scenario, seed: 20260705);

        Assert.Equal(5, scenario.DiversionRequests.Count);
        Assert.All(scenario.Rotations.Where(rotation => rotation.ArrivalSlotTime >= new TimeSpan(15, 0, 0) && rotation.ArrivalSlotTime <= new TimeSpan(18, 0, 0)),
            rotation => Assert.InRange(rotation.HoldingBudgetMinutes, 1, 20));
        Assert.Contains(records, record => record.Type == "CapacityForecast" && Field(record, "reason") == "TyphoonApproach");
        Assert.Contains(records, record => record.Type == "RunwayCapacityChanged" && Field(record, "reason") == "TyphoonApproach");
        Assert.True(records.Count(record => record.Type == "DiversionRequested") >= 5);
        Assert.True(records.Count(record => record.Type == "DiversionAutoRejected") >= 5);
    }

    [Fact]
    public void GmpBlizzardForewarnsClosesAndEmitsRecoveryWave()
    {
        var scenario = LoadScenario("gmp-blizzard");
        var records = RunScenario(scenario, seed: 20260705);

        Assert.Contains(scenario.RunwayClosures, closure =>
            closure.StartTime == new TimeSpan(11, 0, 0) &&
            closure.EndTime == new TimeSpan(13, 0, 0) &&
            closure.Reason == "BlizzardSnowRemoval");
        Assert.Contains(records, record => record.Type == "CapacityForecast" && Field(record, "reason") == "BlizzardSnowRemoval");
        Assert.Contains(records, record => record.Type == "RunwayClosed" && Field(record, "reason") == "BlizzardSnowRemoval");
        Assert.Contains(records, record => record.Type == "RunwayReopened" && Field(record, "reason") == "BlizzardSnowRemoval");
        Assert.Contains(records, record => record.Type == "RecoveryWave" && Field(record, "reason") == "BlizzardSnowRemoval");
    }

    [Theory]
    [MemberData(nameof(ScenarioIds))]
    public void ScriptedScenariosAreHardWhenLeftAlone(string scenarioId)
    {
        var summary = RunSessionAndBuildSummary(scenarioId);

        Assert.True(summary.OtpPercent < 60, $"{scenarioId} unattended OTP expected < 60, got {summary.OtpPercent}.");
    }

    [Fact]
    public void ScenarioSelectorLabelsExposeOneLineDescriptions()
    {
        Assert.Contains("안개 아침", ScenarioDescriptionCatalog.FormatSelectorLabel("gmp-fog"), StringComparison.Ordinal);
        Assert.Contains("태풍 접근", ScenarioDescriptionCatalog.FormatSelectorLabel("cju-typhoon"), StringComparison.Ordinal);
        Assert.Contains("폭설", ScenarioDescriptionCatalog.FormatSelectorLabel("gmp-blizzard"), StringComparison.Ordinal);
        Assert.Equal("gmp-day1", ScenarioDescriptionCatalog.FormatSelectorLabel("gmp-day1"));
    }

    private static DaySummary RunSessionAndBuildSummary(string scenarioId)
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "AirportTycoon-Tkt060", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        try
        {
            using var session = new GameSimulationSession(new GameSimulationSessionOptions(
                ScenarioPath(scenarioId),
                Path.Combine(tempRoot, "sim.jsonl"),
                Path.Combine(tempRoot, "replay.json"),
                "res://Main.tscn",
                "0.6.0-test",
                seed: 20260705,
                initialSpeed: SimulationSpeed.SixteenX));

            var iterations = 0;
            while (!session.IsComplete && iterations < 2400)
            {
                session.AdvanceFrame(30.0d);
                iterations++;
            }

            Assert.True(session.IsComplete, $"{scenarioId} did not finish.");
            return session.BuildDaySummary();
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    private static AirportScenario LoadScenario(string scenarioId)
    {
        return ReplayScenarioLoader.Load(ScenarioPath(scenarioId));
    }

    private static IReadOnlyList<SimEventRecord> RunScenario(AirportScenario scenario, int seed)
    {
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(
            new ManualSimClock(scenario.StartTime),
            new SeededRng(seed),
            scenario,
            sink);

        simulation.Run(SimulationSpeed.SixteenX);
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
