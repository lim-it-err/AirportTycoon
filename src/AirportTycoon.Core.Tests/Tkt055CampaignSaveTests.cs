using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt055CampaignSaveTests
{
    [Fact]
    public void CampaignSaveRoundTripsSingleSlotPayload()
    {
        var tempRoot = CreateTempRoot();
        try
        {
            var store = new CampaignSaveStore(Path.Combine(tempRoot, "campaign.json"));
            var save = CampaignSaveData.CreateNew("CJU", nextDaySeed: 5501) with
            {
                ActiveContracts = new List<CampaignContractSaveData>
                {
                    new("contract-001", "KE", "대한항공 증편"),
                },
            };

            store.Save(save);
            var loaded = store.Load();

            Assert.Equal(CampaignSaveLoadStatus.Loaded, loaded.Status);
            Assert.NotNull(loaded.Save);
            Assert.Equal("CJU", loaded.Save!.AirportId);
            Assert.Equal(1, loaded.Save.DayNumber);
            Assert.Equal(5501, loaded.Save.NextDaySeed);
            Assert.Single(loaded.Save.ActiveContracts);
            Assert.Equal("KE", loaded.Save.ActiveContracts[0].AirlineCode);
            Assert.True(File.Exists(store.SavePath));
        }
        finally
        {
            DeleteTempRoot(tempRoot);
        }
    }

    [Fact]
    public void CorruptCampaignSaveDoesNotThrow()
    {
        var tempRoot = CreateTempRoot();
        try
        {
            var savePath = Path.Combine(tempRoot, "campaign.json");
            File.WriteAllText(savePath, "{ definitely-not-json");

            var loaded = new CampaignSaveStore(savePath).Load();

            Assert.Equal(CampaignSaveLoadStatus.Corrupt, loaded.Status);
            Assert.Null(loaded.Save);
            Assert.False(string.IsNullOrWhiteSpace(loaded.ErrorMessage));
        }
        finally
        {
            DeleteTempRoot(tempRoot);
        }
    }

    [Fact]
    public void CjuAReputationUnlocksIcnCardFromSave()
    {
        var save = CampaignSaveData.CreateNew("CJU", nextDaySeed: 5502) with
        {
            ReputationScore = 88,
            ReputationGrade = "A",
            AirportReputations = new Dictionary<string, CampaignAirportProgressSaveData>(StringComparer.OrdinalIgnoreCase)
            {
                ["CJU"] = new("CJU", 88, "A"),
            },
        };

        var cards = CampaignShellCatalog.CreateAirportCards(save);
        var icn = Assert.Single(cards.Where(card => card.AirportId == "ICN"));

        Assert.False(icn.IsLocked);
        Assert.Equal(string.Empty, icn.UnlockCondition);
    }

    [Fact]
    public void SameCampaignSaveSeedProducesSameSimLog()
    {
        var tempRoot = CreateTempRoot();
        try
        {
            var save = CampaignSaveData.CreateNew("GMP", nextDaySeed: 5510);
            var first = RunSavedCampaignDay(tempRoot, "first", save);
            var second = RunSavedCampaignDay(tempRoot, "second", save);

            Assert.Equal(first, second);
            Assert.Contains(first, line => line.Contains("\"type\":\"SessionStarted\"", StringComparison.Ordinal));
            Assert.Contains(first, line => line.Contains("\"seed\":5510", StringComparison.Ordinal));
        }
        finally
        {
            DeleteTempRoot(tempRoot);
        }
    }

    [Fact]
    public void DaySummaryAdvancesSaveToNextDayWithNextSeed()
    {
        var current = CampaignSaveData.CreateNew("GMP", nextDaySeed: 5520);
        var summary = new DaySummary(
            "gmp-day1",
            departureCount: 10,
            otpPercent: 90,
            averageDelayMinutes: 2.5d,
            maximumDelayMinutes: 9,
            curfewViolationCount: 0,
            averageSatisfaction: 91,
            revenue: 120_000,
            reassignmentCount: 3,
            savedDelayMinutes: 14,
            reputationScore: 92,
            reputationGrade: "A",
            incidents: Array.Empty<DaySummaryIncident>(),
            airlines: Array.Empty<AirlineReputationSummary>());

        var next = current.AdvanceToNextDay(summary, nextDaySeed: 5521);

        Assert.Equal(2, next.DayNumber);
        Assert.Equal(92, next.ReputationScore);
        Assert.Equal("A", next.ReputationGrade);
        Assert.Equal(5521, next.NextDaySeed);
        Assert.True(next.AirportReputations["GMP"].ReputationScore >= 85);
    }

    private static IReadOnlyList<string> RunSavedCampaignDay(string tempRoot, string runId, CampaignSaveData save)
    {
        var runDirectory = Path.Combine(tempRoot, runId);
        Directory.CreateDirectory(runDirectory);
        var options = new GameSimulationSessionOptions(
            scenarioPath: Path.Combine(FindRepositoryRoot(), "data", "scenarios", "m0-basic.json"),
            simLogPath: Path.Combine(runDirectory, "sim.jsonl"),
            replayPath: Path.Combine(runDirectory, "replay.json"),
            scenePath: "res://Main.tscn",
            version: "0.6.0-test",
            seed: save.NextDaySeed,
            initialSpeed: SimulationSpeed.SixteenX);

        using (var session = new GameSimulationSession(options))
        {
            var iterations = 0;
            while (!session.IsComplete && iterations < 160)
            {
                session.AdvanceFrame(1.0d);
                iterations++;
            }

            Assert.True(session.IsComplete);
        }

        return File.ReadAllLines(options.SimLogPath);
    }

    private static string CreateTempRoot()
    {
        var path = Path.Combine(Path.GetTempPath(), "AirportTycoon-Tkt055", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void DeleteTempRoot(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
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
