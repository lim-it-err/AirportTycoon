namespace AirportTycoon.Core.Simulation;

public sealed class StandReassignResult
{
    public StandReassignResult(bool applied, string? rejectionReason, string? standId, int penaltyMinutes)
    {
        Applied = applied;
        RejectionReason = rejectionReason;
        StandId = standId;
        PenaltyMinutes = penaltyMinutes;
    }

    public bool Applied { get; }

    public string? RejectionReason { get; }

    public string? StandId { get; }

    public int PenaltyMinutes { get; }
}
