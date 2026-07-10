using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt063ScenarioPromotionTests
{
    public static IEnumerable<object[]> BatchScenarioIds()
    {
        yield return new object[] { "gmp-chuseok" };
        yield return new object[] { "gmp-aog" };
        yield return new object[] { "gmp-summit" };
        yield return new object[] { "gmp-bus-strike" };
        yield return new object[] { "gmp-suneung" };
        yield return new object[] { "gmp-redeye-inbound" };
        yield return new object[] { "cju-fieldtrip" };
        yield return new object[] { "gmp-calm-bonus" };
    }

    public static IEnumerable<object[]> BriefingForecasts()
    {
        yield return new object[] { "gmp-chuseok", "ChuseokMorningRush" };
        yield return new object[] { "gmp-aog", "AogHydraulicLeak" };
        yield return new object[] { "gmp-summit", "SummitSecuritySweep" };
        yield return new object[] { "gmp-bus-strike", "StrikeGridlockInbound" };
        yield return new object[] { "gmp-suneung", "ExamDayFog" };
        yield return new object[] { "gmp-redeye-inbound", "HanedaDepartureBacklog" };
        yield return new object[] { "cju-fieldtrip", "FieldTripCharterSlip" };
        yield return new object[] { "gmp-calm-bonus", "다이버전 요청" };
    }

    [Theory]
    [MemberData(nameof(BatchScenarioIds))]
    public void BatchScenariosLoadAndFinishDeterministically(string scenarioId)
    {
        var scenario = LoadScenario(scenarioId);
        var first = RunScenario(scenario, seed: 20260709);
        var second = RunScenario(scenario, seed: 20260709);

        Assert.Equal(first.Select(record => record.ToJsonLine()), second.Select(record => record.ToJsonLine()));
        Assert.Contains(first, record => record.Type == "SimulationFinished");
    }

    [Theory]
    [MemberData(nameof(BriefingForecasts))]
    public void BatchScenarioBriefingsExposeFirstCrisis(string scenarioId, string expectedText)
    {
        var scenario = LoadScenario(scenarioId);
        var forecasts = CampaignShellCatalog.BuildSpecialForecasts(scenario).ToArray();

        Assert.NotEmpty(forecasts);
        Assert.Contains(expectedText, forecasts[0], StringComparison.Ordinal);

        var briefing = CampaignShellCatalog.BuildDayBriefing(
            scenario.RunwayId.StartsWith("RWY07", StringComparison.OrdinalIgnoreCase) ? "CJU" : "GMP",
            dayNumber: 1,
            reputationSummary: "평판 테스트",
            arrivalCount: scenario.Rotations.Count,
            departureCount: scenario.Rotations.Count(rotation => rotation.DepartureSlotTime.HasValue),
            peakWindows: Array.Empty<CampaignPeakWindow>(),
            specialForecasts: forecasts);
        Assert.Contains(expectedText, briefing.SpecialForecast, StringComparison.Ordinal);
    }

    [Fact]
    public void ScenarioSelectorLabelsExposeBatchDescriptions()
    {
        Assert.Contains("추석 만석 러시", ScenarioDescriptionCatalog.FormatSelectorLabel("gmp-chuseok"), StringComparison.Ordinal);
        Assert.Contains("AOG 도미노", ScenarioDescriptionCatalog.FormatSelectorLabel("gmp-aog"), StringComparison.Ordinal);
        Assert.Contains("국빈 방문", ScenarioDescriptionCatalog.FormatSelectorLabel("gmp-summit"), StringComparison.Ordinal);
        Assert.Contains("버스 파업", ScenarioDescriptionCatalog.FormatSelectorLabel("gmp-bus-strike"), StringComparison.Ordinal);
        Assert.Contains("수능일", ScenarioDescriptionCatalog.FormatSelectorLabel("gmp-suneung"), StringComparison.Ordinal);
        Assert.Contains("커퓨 전쟁", ScenarioDescriptionCatalog.FormatSelectorLabel("gmp-redeye-inbound"), StringComparison.Ordinal);
        Assert.Contains("수학여행 제주", ScenarioDescriptionCatalog.FormatSelectorLabel("cju-fieldtrip"), StringComparison.Ordinal);
        Assert.Contains("평온한 보너스 날", ScenarioDescriptionCatalog.FormatSelectorLabel("gmp-calm-bonus"), StringComparison.Ordinal);
    }

    [Fact]
    public void GmpChuseokKeepsCurfewShowdownDelays()
    {
        var records = RunScenario(LoadScenario("gmp-chuseok"), seed: 20260709);

        Assert.True(Count(records, "DelayInjected", "CurfewShowdown") >= 2);
        Assert.Contains(records, record => record.Type == "SimulationFinished" && record.Time >= new TimeSpan(23, 0, 0));
    }

    [Fact]
    public void GmpAogMaterializesStandOverlapPressure()
    {
        var records = RunScenario(LoadScenario("gmp-aog"), seed: 20260709);

        Assert.Contains(records, record => record.Type == "DelayInjected" && Field(record, "reason") == "AogHydraulicLeak");
        Assert.Contains(records, record => record.Type == "DelayInjected" && Field(record, "reason") == "AogAvionicsFault");
        Assert.True(Count(records, "StandOverlapMaterialized") >= 2);
    }

    [Fact]
    public void GmpSummitClosesAndReopensThreeVipWindows()
    {
        var records = RunScenario(LoadScenario("gmp-summit"), seed: 20260709);

        Assert.Equal(3, Count(records, "RunwayClosed"));
        Assert.Equal(3, Count(records, "RunwayReopened"));
        Assert.True(Count(records, "AirborneHolding") >= 8);
    }

    [Fact]
    public void GmpBusStrikeRunsWithOneBusAndQueueHolds()
    {
        var scenario = LoadScenario("gmp-bus-strike");
        var records = RunScenario(scenario, seed: 20260709);

        Assert.Equal(1, scenario.BusFleet?.Count);
        Assert.Contains(records, record => record.Type == "BusQueueChanged" && Field(record, "fleetCount") == "1");
        Assert.True(Count(records, "TaxiHold", "BusQueue") >= 3);
    }

    [Fact]
    public void GmpSuneungKeepsListeningTestClosuresAndFuelWarnings()
    {
        var records = RunScenario(LoadScenario("gmp-suneung"), seed: 20260709);

        Assert.Equal(3, Count(records, "RunwayClosed", "ListeningTest"));
        Assert.True(Count(records, "FuelEmergencyWarning") >= 2);
        Assert.Equal(0, Count(records, "FuelEmergencyDeclared"));
    }

    [Fact]
    public void GmpRedeyeInboundKeepsFuelWarningsWithoutBaselineDeclaration()
    {
        var records = RunScenario(LoadScenario("gmp-redeye-inbound"), seed: 20260709);

        Assert.True(Count(records, "FuelEmergencyWarning") >= 3);
        Assert.Equal(0, Count(records, "FuelEmergencyDeclared"));
    }

    [Fact]
    public void CjuFieldtripSaturatesTheBusFleet()
    {
        var scenario = LoadScenario("cju-fieldtrip");
        var records = RunScenario(scenario, seed: 20260709);

        Assert.Equal(6, scenario.BusFleet?.Count);
        Assert.Contains(records, record => record.Type == "BusQueueChanged" && Field(record, "activeBuses") == "6");
        Assert.True(Count(records, "TaxiHold", "BusQueue") >= 1);
    }

    [Fact]
    public void GmpCalmBonusKeepsDiversionOpportunityArc()
    {
        var scenario = LoadScenario("gmp-calm-bonus");
        var records = RunScenario(scenario, seed: 20260709);

        Assert.Equal(4, scenario.DiversionRequests.Count);
        Assert.True(Count(records, "DiversionRequested") >= 4);
        Assert.True(Count(records, "DiversionAutoRejected") >= 4);
        Assert.Equal(0, Count(records, "TaxiHold"));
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

    private static int Count(IReadOnlyList<SimEventRecord> records, string eventType, string? reason = null)
    {
        return records.Count(record =>
            record.Type == eventType &&
            (reason is null || Field(record, "reason") == reason));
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
