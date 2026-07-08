namespace AirportTycoon.Game.Runtime;

public sealed record CampaignDayBriefing(
    string AirportId,
    string AirportName,
    int DayNumber,
    string ReputationSummary,
    int ArrivalCount,
    int DepartureCount,
    string PeakSummary,
    string? SpecialForecast,
    string ScenarioFileName);
