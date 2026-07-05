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
        int penaltyMinutes)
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

    public bool IsOccupied => !string.IsNullOrWhiteSpace(DepartureFlightNumber);
}
