namespace AirportTycoon.Core.Simulation;

public sealed class RecoveryQueueAssignment
{
    public RecoveryQueueAssignment(string flightNumber, TimeSpan assignedSlot)
    {
        FlightNumber = flightNumber ?? throw new ArgumentNullException(nameof(flightNumber));
        AssignedSlot = assignedSlot;
    }

    public string FlightNumber { get; }

    public TimeSpan AssignedSlot { get; }
}
