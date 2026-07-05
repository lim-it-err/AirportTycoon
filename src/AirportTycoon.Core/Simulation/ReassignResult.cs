namespace AirportTycoon.Core.Simulation;

public sealed class ReassignResult
{
    public ReassignResult(bool applied, string? rejectionReason, IEnumerable<ReassignAffectedFlight> affectedFlights)
    {
        Applied = applied;
        RejectionReason = rejectionReason;
        AffectedFlights = (affectedFlights ?? throw new ArgumentNullException(nameof(affectedFlights))).ToArray();
    }

    public bool Applied { get; }

    public string? RejectionReason { get; }

    public IReadOnlyList<ReassignAffectedFlight> AffectedFlights { get; }
}
