namespace AirportTycoon.Core.Simulation;

public sealed class RecoveryQueueResult
{
    public RecoveryQueueResult(bool applied, string? rejectionReason, IEnumerable<RecoveryQueueAssignment> assignments, IEnumerable<ReassignAffectedFlight> affectedFlights)
    {
        Applied = applied;
        RejectionReason = rejectionReason;
        Assignments = (assignments ?? throw new ArgumentNullException(nameof(assignments))).ToArray();
        AffectedFlights = (affectedFlights ?? throw new ArgumentNullException(nameof(affectedFlights))).ToArray();
    }

    public bool Applied { get; }

    public string? RejectionReason { get; }

    public IReadOnlyList<RecoveryQueueAssignment> Assignments { get; }

    public IReadOnlyList<ReassignAffectedFlight> AffectedFlights { get; }
}
