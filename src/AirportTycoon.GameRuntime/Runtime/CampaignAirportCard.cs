namespace AirportTycoon.Game.Runtime;

public sealed record CampaignAirportCard(
    string AirportId,
    string Name,
    string DifficultyLabel,
    string FlightCountLabel,
    string ConstraintSummary,
    string ReputationSummary,
    string BestRecordSummary,
    bool IsLocked,
    string UnlockCondition,
    string ScenarioFileName);
