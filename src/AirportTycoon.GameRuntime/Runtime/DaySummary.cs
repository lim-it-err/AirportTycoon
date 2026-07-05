namespace AirportTycoon.Game.Runtime;

public sealed class DaySummary
{
    public DaySummary(
        string scenarioId,
        int departureCount,
        int otpPercent,
        double averageDelayMinutes,
        int maximumDelayMinutes,
        int curfewViolationCount,
        int averageSatisfaction,
        int revenue,
        int reassignmentCount,
        int savedDelayMinutes,
        int reputationScore,
        string reputationGrade,
        IEnumerable<DaySummaryIncident> incidents,
        IEnumerable<AirlineReputationSummary> airlines)
    {
        ScenarioId = scenarioId;
        DepartureCount = departureCount;
        OtpPercent = otpPercent;
        AverageDelayMinutes = averageDelayMinutes;
        MaximumDelayMinutes = maximumDelayMinutes;
        CurfewViolationCount = curfewViolationCount;
        AverageSatisfaction = averageSatisfaction;
        Revenue = revenue;
        ReassignmentCount = reassignmentCount;
        SavedDelayMinutes = savedDelayMinutes;
        ReputationScore = reputationScore;
        ReputationGrade = reputationGrade;
        Incidents = incidents.ToArray();
        Airlines = airlines.ToArray();
    }

    public string ScenarioId { get; }

    public int DepartureCount { get; }

    public int OtpPercent { get; }

    public double AverageDelayMinutes { get; }

    public int MaximumDelayMinutes { get; }

    public int CurfewViolationCount { get; }

    public int AverageSatisfaction { get; }

    public int Revenue { get; }

    public int ReassignmentCount { get; }

    public int SavedDelayMinutes { get; }

    public int ReputationScore { get; }

    public string ReputationGrade { get; }

    public IReadOnlyList<DaySummaryIncident> Incidents { get; }

    public IReadOnlyList<AirlineReputationSummary> Airlines { get; }
}
