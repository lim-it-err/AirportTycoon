using AirportTycoon.Core.Simulation;

namespace AirportTycoon.Game.Runtime;

public sealed class BoardSlotPreview
{
    public BoardSlotPreview(TimeSpan slotTime, bool canApply, string? rejectionReason, IEnumerable<ReassignAffectedFlight> affectedFlights)
    {
        SlotTime = slotTime;
        CanApply = canApply;
        RejectionReason = rejectionReason;
        AffectedFlights = (affectedFlights ?? throw new ArgumentNullException(nameof(affectedFlights))).ToArray();
    }

    public TimeSpan SlotTime { get; }

    public bool CanApply { get; }

    public string? RejectionReason { get; }

    public IReadOnlyList<ReassignAffectedFlight> AffectedFlights { get; }
}
