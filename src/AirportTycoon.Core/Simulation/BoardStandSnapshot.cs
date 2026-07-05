namespace AirportTycoon.Core.Simulation;

public sealed class BoardStandSnapshot
{
    public BoardStandSnapshot(
        string standId,
        StandType standType,
        string? rotationId,
        string? arrivalFlightNumber,
        string? departureFlightNumber,
        string? aircraftId,
        TimeSpan? occupiedFromTime,
        TimeSpan? occupiedUntilTime,
        float occupancyProgress,
        int penaltyMinutes,
        int waitingPassengerCount,
        PassengerPhase? passengerPhase,
        bool hasBusQueue,
        bool hasOverlapForecast = false)
    {
        StandId = standId ?? throw new ArgumentNullException(nameof(standId));
        StandType = standType;
        RotationId = rotationId;
        ArrivalFlightNumber = arrivalFlightNumber;
        DepartureFlightNumber = departureFlightNumber;
        AircraftId = aircraftId;
        OccupiedFromTime = occupiedFromTime;
        OccupiedUntilTime = occupiedUntilTime;
        OccupancyProgress = occupancyProgress;
        PenaltyMinutes = penaltyMinutes;
        WaitingPassengerCount = waitingPassengerCount;
        PassengerPhase = passengerPhase;
        HasBusQueue = hasBusQueue;
        HasOverlapForecast = hasOverlapForecast;
    }

    public string StandId { get; }

    public StandType StandType { get; }

    public string? RotationId { get; }

    public string? ArrivalFlightNumber { get; }

    public string? DepartureFlightNumber { get; }

    public string? AircraftId { get; }

    public TimeSpan? OccupiedFromTime { get; }

    public TimeSpan? OccupiedUntilTime { get; }

    public float OccupancyProgress { get; }

    public int PenaltyMinutes { get; }

    public int WaitingPassengerCount { get; }

    public PassengerPhase? PassengerPhase { get; }

    public bool HasBusQueue { get; }

    public bool HasOverlapForecast { get; }

    public bool IsOccupied => !string.IsNullOrWhiteSpace(DepartureFlightNumber);
}
