using AirportTycoon.Core.Replay;
using AirportTycoon.Game.Runtime;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt056CampaignOfferTests
{
    [Fact]
    public void OffersAppearDeterministicallyEveryThirdCampaignDay()
    {
        var dayTwo = CampaignSaveData.CreateNew("GMP", nextDaySeed: 5601) with { DayNumber = 2 };
        var dayThree = CampaignSaveData.CreateNew("GMP", nextDaySeed: FindSeedWithOffers()) with { DayNumber = 3 };

        Assert.Empty(CampaignOfferGenerator.Generate(dayTwo));
        var first = CampaignOfferGenerator.Generate(dayThree);
        var second = CampaignOfferGenerator.Generate(dayThree);

        Assert.InRange(first.Count, 1, 2);
        Assert.Equal(first, second);
    }

    [Fact]
    public void AcceptedOfferStoresNegotiatedTimeOffset()
    {
        var offer = CampaignOfferGenerator.Generate(CampaignSaveData.CreateNew("GMP", FindSeedWithOffers()) with { DayNumber = 3 })[0];

        var contract = offer.Accept(30);

        Assert.Equal(offer.OfferId, contract.OfferId);
        Assert.Equal(30, contract.TimeOffsetMinutes);
        Assert.Equal(offer.RoundTripsPerDay, contract.RoundTripsPerDay);
        Assert.Equal(offer.DurationDays, contract.RemainingDays);
        Assert.Equal(offer.RevenueBonusPerDeparture, contract.RevenueBonusPerDeparture);
    }

    [Fact]
    public void OverlayMergeLeavesBaseScenarioUnchangedAndAddsContractFlights()
    {
        var tempRoot = CreateTempRoot();
        try
        {
            var basePath = Path.Combine(FindRepositoryRoot(), "data", "scenarios", "m0-basic.json");
            var before = File.ReadAllText(basePath);
            var contract = new CampaignContractSaveData("CON-TKT056", "KE", "대한항공 테스트")
            {
                OfferId = "OFFER-TKT056",
                RoundTripsPerDay = 2,
                PreferredArrivalTime = "09:00",
                TimeOffsetMinutes = -30,
                RemainingDays = 2,
                RevenueBonusPerDeparture = 700_000,
            };
            var mergedPath = CampaignScenarioOverlayBuilder.WriteMergedScenario(
                basePath,
                new[] { contract },
                Path.Combine(tempRoot, "merged.json"));

            var merged = ReplayScenarioLoader.Load(mergedPath);

            Assert.Equal(before, File.ReadAllText(basePath));
            Assert.Contains(merged.Rotations, rotation => rotation.RotationId == "CON-TKT056-R1" && rotation.ArrivalSlotTime == new TimeSpan(8, 30, 0));
            Assert.Contains(merged.Rotations, rotation => rotation.RotationId == "CON-TKT056-R2");
        }
        finally
        {
            DeleteTempRoot(tempRoot);
        }
    }

    [Fact]
    public void ContractRevenueBonusIsIncludedInDaySummary()
    {
        var lines = new[]
        {
            "{\"t\":\"06:00:00\",\"seq\":1,\"type\":\"SlotAssigned\",\"flight\":\"KE9001\",\"runway\":\"RWY07\",\"slot\":\"06:40\",\"operation\":\"Departure\"}",
            "{\"t\":\"06:40:00\",\"seq\":2,\"type\":\"AircraftDeparted\",\"flight\":\"KE9001\",\"aircraft\":\"HL1\",\"runway\":\"RWY07\",\"slot\":\"06:40\",\"sizeClass\":\"Narrow\"}",
            "{\"t\":\"06:45:00\",\"seq\":3,\"type\":\"SatisfactionChanged\",\"flight\":\"KE9001\",\"passengers\":100,\"score\":91,\"delayMin\":0,\"delayPenalty\":0,\"onboardWaitPenalty\":0,\"remotePenalty\":0}",
        };
        var contract = new CampaignContractSaveData("CON-KE", "KE", "대한항공 테스트")
        {
            RemainingDays = 1,
            RevenueBonusPerDeparture = 700_000,
        };

        var withoutContract = new DaySummaryAggregator().AggregateLines(lines);
        var withContract = new DaySummaryAggregator().AggregateLines(lines, new[] { contract });

        Assert.Equal(withoutContract.Revenue + 700_000, withContract.Revenue);
    }

    [Fact]
    public void ContractExpiresWhenRemainingDaysReachZero()
    {
        var save = CampaignSaveData.CreateNew("GMP", nextDaySeed: 5602) with
        {
            ActiveContracts = new List<CampaignContractSaveData>
            {
                new("CON-EXP", "TW", "티웨이 만료 테스트")
                {
                    RemainingDays = 1,
                },
            },
        };
        var summary = new DaySummary(
            "m0-basic",
            0,
            100,
            0,
            0,
            0,
            100,
            0,
            0,
            0,
            90,
            "A",
            Array.Empty<DaySummaryIncident>(),
            Array.Empty<AirlineReputationSummary>());

        var next = save.AdvanceToNextDay(summary, nextDaySeed: 5603);

        Assert.Empty(next.ActiveContracts);
    }

    private static int FindSeedWithOffers()
    {
        for (var seed = 5600; seed < 5700; seed++)
        {
            var save = CampaignSaveData.CreateNew("GMP", seed) with { DayNumber = 3 };
            if (CampaignOfferGenerator.Generate(save).Count > 0)
            {
                return seed;
            }
        }

        throw new InvalidOperationException("오퍼 생성 seed를 찾지 못했습니다.");
    }

    private static string CreateTempRoot()
    {
        var path = Path.Combine(FindRepositoryRoot(), "logs", "tkt056-tests", Guid.NewGuid().ToString("N"));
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
