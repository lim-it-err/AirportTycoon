namespace AirportTycoon.Game.Runtime;

public sealed record CampaignSaveData
{
    public const int InitialReputationScore = 75;

    public string AirportId { get; init; } = "GMP";

    public int DayNumber { get; init; } = 1;

    public int ReputationScore { get; init; } = InitialReputationScore;

    public string ReputationGrade { get; init; } = BuildReputationGrade(InitialReputationScore);

    public int NextDaySeed { get; init; }

    public List<CampaignContractSaveData> ActiveContracts { get; init; } = new();

    public Dictionary<string, CampaignAirportProgressSaveData> AirportReputations { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public static CampaignSaveData CreateNew(string airportId, int nextDaySeed)
    {
        var normalizedAirportId = NormalizeAirportId(airportId);
        return new CampaignSaveData
        {
            AirportId = normalizedAirportId,
            DayNumber = 1,
            ReputationScore = InitialReputationScore,
            ReputationGrade = BuildReputationGrade(InitialReputationScore),
            NextDaySeed = nextDaySeed,
            ActiveContracts = new List<CampaignContractSaveData>(),
            AirportReputations = new Dictionary<string, CampaignAirportProgressSaveData>(StringComparer.OrdinalIgnoreCase)
            {
                [normalizedAirportId] = new(normalizedAirportId, InitialReputationScore, BuildReputationGrade(InitialReputationScore)),
            },
        };
    }

    public CampaignSaveData AdvanceToNextDay(DaySummary summary, int nextDaySeed)
    {
        ArgumentNullException.ThrowIfNull(summary);

        var airportId = NormalizeAirportId(AirportId);
        var reputations = new Dictionary<string, CampaignAirportProgressSaveData>(AirportReputations, StringComparer.OrdinalIgnoreCase)
        {
            [airportId] = new(airportId, summary.ReputationScore, summary.ReputationGrade),
        };

        return new CampaignSaveData
        {
            AirportId = airportId,
            DayNumber = Math.Max(1, DayNumber) + 1,
            ReputationScore = summary.ReputationScore,
            ReputationGrade = summary.ReputationGrade,
            NextDaySeed = nextDaySeed,
            ActiveContracts = ActiveContracts
                .Select(contract => contract.AdvanceOneDay())
                .Where(contract => contract.RemainingDays > 0)
                .ToList(),
            AirportReputations = reputations,
        };
    }

    public bool UnlocksIcn()
    {
        return AirportReputations.TryGetValue("CJU", out var cju) && cju.ReputationScore >= 85;
    }

    public string BuildTitleSummary()
    {
        return $"{AirportId} D+{Math.Max(1, DayNumber)} · 평판 {ReputationGrade} ({ReputationScore})";
    }

    public string BuildReputationSummary()
    {
        return $"평판 {ReputationGrade} ({ReputationScore})";
    }

    public static string BuildReputationGrade(int score)
    {
        return score >= 85 ? "A" : score >= 70 ? "B" : score >= 40 ? "C" : "D";
    }

    private static string NormalizeAirportId(string airportId)
    {
        return string.IsNullOrWhiteSpace(airportId)
            ? "GMP"
            : airportId.Trim().ToUpperInvariant();
    }
}

public sealed record CampaignContractSaveData(
    string ContractId,
    string AirlineCode,
    string DisplayName)
{
    public string OfferId { get; init; } = string.Empty;

    public int RoundTripsPerDay { get; init; } = 1;

    public string PreferredArrivalTime { get; init; } = "09:00";

    public int DurationDays { get; init; } = 3;

    public int RemainingDays { get; init; } = 3;

    public int TimeOffsetMinutes { get; init; }

    public bool RemoteStandAllowed { get; init; } = true;

    public int RevenueBonusPerDeparture { get; init; } = 600_000;

    public CampaignContractSaveData AdvanceOneDay()
    {
        return this with { RemainingDays = Math.Max(0, RemainingDays - 1) };
    }
}

public sealed record CampaignAirportProgressSaveData(
    string AirportId,
    int ReputationScore,
    string ReputationGrade);
