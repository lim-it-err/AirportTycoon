namespace AirportTycoon.Core.Simulation;

public sealed class BoardFlightSnapshot
{
    public BoardFlightSnapshot(
        string rotationId,
        string aircraftId,
        string flightNumber,
        string linkedFlightNumber,
        string runwayId,
        RunwayOperationType operationType,
        TimeSpan slotTime,
        FlightPhase phase,
        BoardFlightVisualStatus visualStatus,
        int delayMinutes,
        bool isLocked,
        string statusText,
        string? waitingReason,
        int? expectedWaitMinutes)
    {
        RotationId = rotationId ?? throw new ArgumentNullException(nameof(rotationId));
        AircraftId = aircraftId ?? throw new ArgumentNullException(nameof(aircraftId));
        FlightNumber = flightNumber ?? throw new ArgumentNullException(nameof(flightNumber));
        LinkedFlightNumber = linkedFlightNumber ?? throw new ArgumentNullException(nameof(linkedFlightNumber));
        RunwayId = runwayId ?? throw new ArgumentNullException(nameof(runwayId));
        OperationType = operationType;
        SlotTime = slotTime;
        Phase = phase;
        VisualStatus = visualStatus;
        DelayMinutes = delayMinutes;
        IsLocked = isLocked;
        StatusText = statusText ?? throw new ArgumentNullException(nameof(statusText));
        WaitingReason = waitingReason;
        ExpectedWaitMinutes = expectedWaitMinutes;
    }

    public string RotationId { get; }

    public string AircraftId { get; }

    public string FlightNumber { get; }

    public string LinkedFlightNumber { get; }

    public string RunwayId { get; }

    public RunwayOperationType OperationType { get; }

    public TimeSpan SlotTime { get; }

    public FlightPhase Phase { get; }

    public BoardFlightVisualStatus VisualStatus { get; }

    public int DelayMinutes { get; }

    public bool IsLocked { get; }

    public string StatusText { get; }

    public string? WaitingReason { get; }

    public int? ExpectedWaitMinutes { get; }
}
