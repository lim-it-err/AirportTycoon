namespace AirportTycoon.Game.Runtime;

public static class CampaignOfferGenerator
{
    private static readonly OfferTemplate[] Templates =
    {
        new("KE", "대한항공", 2, new TimeSpan(8, 30, 0), 3, RemoteAllowed: true, RevenueBonus: 700_000),
        new("OZ", "아시아나", 1, new TimeSpan(10, 0, 0), 4, RemoteAllowed: false, RevenueBonus: 900_000),
        new("7C", "제주항공", 2, new TimeSpan(13, 30, 0), 3, RemoteAllowed: true, RevenueBonus: 550_000),
        new("TW", "티웨이", 1, new TimeSpan(17, 0, 0), 2, RemoteAllowed: false, RevenueBonus: 800_000),
    };

    public static IReadOnlyList<CampaignOffer> Generate(CampaignSaveData? save)
    {
        if (save is null || save.DayNumber % 3 != 0)
        {
            return Array.Empty<CampaignOffer>();
        }

        var rng = new Random(save.NextDaySeed ^ (save.DayNumber * 7919));
        var count = rng.Next(0, 3);
        if (count == 0)
        {
            return Array.Empty<CampaignOffer>();
        }

        return Templates
            .OrderBy(_ => rng.Next())
            .Take(count)
            .Select((template, index) => new CampaignOffer(
                $"D{save.DayNumber:000}-{template.AirlineCode}-{index + 1}",
                template.AirlineCode,
                template.AirlineName,
                template.RoundTripsPerDay,
                template.PreferredArrivalTime,
                template.DurationDays,
                template.RemoteAllowed,
                template.RevenueBonus))
            .ToArray();
    }

    private sealed record OfferTemplate(
        string AirlineCode,
        string AirlineName,
        int RoundTripsPerDay,
        TimeSpan PreferredArrivalTime,
        int DurationDays,
        bool RemoteAllowed,
        int RevenueBonus);
}
