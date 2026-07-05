namespace AirportTycoon.Game.Runtime;

public sealed class RecoveryQueueItem
{
    public RecoveryQueueItem(string flightNumber, string rotationId, TimeSpan currentSlot, int delayMinutes, int curfewRemainingMinutes, int downstreamFlightCount, bool isPriorityMarked)
    {
        FlightNumber = flightNumber ?? throw new ArgumentNullException(nameof(flightNumber));
        RotationId = rotationId ?? throw new ArgumentNullException(nameof(rotationId));
        CurrentSlot = currentSlot;
        DelayMinutes = delayMinutes;
        CurfewRemainingMinutes = curfewRemainingMinutes;
        DownstreamFlightCount = downstreamFlightCount;
        IsPriorityMarked = isPriorityMarked;
    }

    public string FlightNumber { get; }

    public string RotationId { get; }

    public TimeSpan CurrentSlot { get; }

    public int DelayMinutes { get; }

    public int CurfewRemainingMinutes { get; }

    public int DownstreamFlightCount { get; }

    public bool IsPriorityMarked { get; }
}
