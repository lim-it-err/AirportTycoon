namespace AirportTycoon.Core.Simulation;

public sealed class BoardStandAllocationSnapshot
{
    public BoardStandAllocationSnapshot(
        string standId,
        StandType standType,
        string rotationId,
        string arrivalFlightNumber,
        string departureFlightNumber,
        string aircraftId,
        TimeSpan occupiedFromTime,
        TimeSpan occupiedUntilTime,
        float occupancyProgress,
        int penaltyMinutes,
        bool isLocked)
    {
        StandId = standId ?? throw new ArgumentNullException(nameof(standId));
        StandType = standType;
        RotationId = rotationId ?? throw new ArgumentNullException(nameof(rotationId));
        ArrivalFlightNumber = arrivalFlightNumber ?? throw new ArgumentNullException(nameof(arrivalFlightNumber));
        DepartureFlightNumber = departureFlightNumber ?? throw new ArgumentNullException(nameof(departureFlightNumber));
        AircraftId = aircraftId ?? throw new ArgumentNullException(nameof(aircraftId));
        OccupiedFromTime = occupiedFromTime;
        OccupiedUntilTime = occupiedUntilTime;
        OccupancyProgress = occupancyProgress;
        PenaltyMinutes = penaltyMinutes;
        IsLocked = isLocked;
    }

    public string StandId { get; }

    public StandType StandType { get; }

    public string RotationId { get; }

    public string ArrivalFlightNumber { get; }

    public string DepartureFlightNumber { get; }

    public string AircraftId { get; }

    public TimeSpan OccupiedFromTime { get; }

    public TimeSpan OccupiedUntilTime { get; }

    public float OccupancyProgress { get; }

    public int PenaltyMinutes { get; }

    public bool IsLocked { get; }
}
