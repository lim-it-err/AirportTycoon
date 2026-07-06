namespace AirportTycoon.Core.Simulation;

public sealed class StandReassignResult
{
    public StandReassignResult(bool applied, string? rejectionReason, string? standId, int penaltyMinutes, string? penaltyReason = null)
    {
        Applied = applied;
        RejectionReason = rejectionReason;
        StandId = standId;
        PenaltyMinutes = penaltyMinutes;
        PenaltyReason = penaltyReason;
    }

    public bool Applied { get; }

    public string? RejectionReason { get; }

    public string? StandId { get; }

    public int PenaltyMinutes { get; }

    public string? PenaltyReason { get; }
}
