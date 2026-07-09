using AirportTycoon.Game.Runtime;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt054CampaignShellTests
{
    [Fact]
    public void AirportCardsExposeThreeCampaignChoicesWithIcnLocked()
    {
        var cards = CampaignShellCatalog.CreateAirportCards();

        Assert.Equal(3, cards.Count);
        Assert.Contains(cards, card => card.AirportId == "GMP" && !card.IsLocked);
        Assert.Contains(cards, card => card.AirportId == "CJU" && !card.IsLocked);

        var icn = Assert.Single(cards.Where(card => card.AirportId == "ICN"));
        Assert.True(icn.IsLocked);
        Assert.Contains("CJU 평판 A", icn.UnlockCondition, StringComparison.Ordinal);
    }

    [Fact]
    public void BriefingKeepsOnlyOneSpecialForecast()
    {
        var briefing = CampaignShellCatalog.BuildDayBriefing(
            "CJU",
            dayNumber: 2,
            reputationSummary: "평판 B",
            arrivalCount: 98,
            departureCount: 98,
            new[]
            {
                new CampaignPeakWindow(new TimeSpan(8, 0, 0), new TimeSpan(9, 0, 0), 18),
                new CampaignPeakWindow(new TimeSpan(18, 0, 0), new TimeSpan(19, 0, 0), 16),
            },
            new[] { "08:10-09:30 활주로 용량 8/h", "09:05-09:25 활주로 폐쇄" });

        Assert.Equal("제주 (CJU)", briefing.AirportName);
        Assert.Equal(2, briefing.DayNumber);
        Assert.Equal("08:10-09:30 활주로 용량 8/h", briefing.SpecialForecast);
        Assert.Contains("08:00-09:00 18회", briefing.PeakSummary, StringComparison.Ordinal);
    }

    [Fact]
    public void EmptyBriefingValuesAreClampedForDisplay()
    {
        var briefing = CampaignShellCatalog.BuildDayBriefing(
            "GMP",
            dayNumber: -1,
            reputationSummary: "",
            arrivalCount: -5,
            departureCount: -4,
            Array.Empty<CampaignPeakWindow>(),
            Array.Empty<string>());

        Assert.Equal(1, briefing.DayNumber);
        Assert.Equal(0, briefing.ArrivalCount);
        Assert.Equal(0, briefing.DepartureCount);
        Assert.Equal("피크 없음", briefing.PeakSummary);
        Assert.Null(briefing.SpecialForecast);
        Assert.Equal("평판 B+", briefing.ReputationSummary);
    }
}
