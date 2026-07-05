namespace AirportTycoon.Core.Simulation;

public sealed class DiversionDecisionResult
{
    public DiversionDecisionResult(bool applied, string? rejectionReason, TimeSpan? assignedSlot = null)
    {
        Applied = applied;
        RejectionReason = rejectionReason;
        AssignedSlot = assignedSlot;
    }

    public bool Applied { get; }

    public string? RejectionReason { get; }

    public TimeSpan? AssignedSlot { get; }
}
