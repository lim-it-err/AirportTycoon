namespace AirportTycoon.Core.Simulation;

public sealed class ReassignPreview
{
    public ReassignPreview(bool canApply, string? rejectionReason, IEnumerable<ReassignAffectedFlight> affectedFlights)
    {
        CanApply = canApply;
        RejectionReason = rejectionReason;
        AffectedFlights = (affectedFlights ?? throw new ArgumentNullException(nameof(affectedFlights))).ToArray();
    }

    public bool CanApply { get; }

    public string? RejectionReason { get; }

    public IReadOnlyList<ReassignAffectedFlight> AffectedFlights { get; }
}
