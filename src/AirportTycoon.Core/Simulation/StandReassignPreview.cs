namespace AirportTycoon.Core.Simulation;

public sealed class StandReassignPreview
{
    public StandReassignPreview(string standId, bool canApply, string? rejectionReason, int penaltyMinutes, string? penaltyReason = null)
    {
        StandId = standId ?? throw new ArgumentNullException(nameof(standId));
        CanApply = canApply;
        RejectionReason = rejectionReason;
        PenaltyMinutes = penaltyMinutes;
        PenaltyReason = penaltyReason;
    }

    public string StandId { get; }

    public bool CanApply { get; }

    public string? RejectionReason { get; }

    public int PenaltyMinutes { get; }

    public string? PenaltyReason { get; }
}
