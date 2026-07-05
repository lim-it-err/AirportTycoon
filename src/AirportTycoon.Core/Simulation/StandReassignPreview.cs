namespace AirportTycoon.Core.Simulation;

public sealed class StandReassignPreview
{
    public StandReassignPreview(string standId, bool canApply, string? rejectionReason, int penaltyMinutes)
    {
        StandId = standId ?? throw new ArgumentNullException(nameof(standId));
        CanApply = canApply;
        RejectionReason = rejectionReason;
        PenaltyMinutes = penaltyMinutes;
    }

    public string StandId { get; }

    public bool CanApply { get; }

    public string? RejectionReason { get; }

    public int PenaltyMinutes { get; }
}
