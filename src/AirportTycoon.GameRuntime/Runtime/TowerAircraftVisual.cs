using System.Numerics;
using AirportTycoon.Core.Simulation;

namespace AirportTycoon.Game.Runtime;

public sealed class TowerAircraftVisual
{
    public TowerAircraftVisual(
        string rotationId,
        string arrivalFlightNumber,
        string departureFlightNumber,
        string displayFlightNumber,
        string aircraftId,
        string? standId,
        Vector2 position,
        BoardFlightVisualStatus visualStatus,
        AircraftSizeClass sizeClass,
        bool isHolding,
        bool isParked,
        bool isLocked,
        string? waitingReason,
        int penaltyMinutes,
        float opacity)
    {
        RotationId = rotationId;
        ArrivalFlightNumber = arrivalFlightNumber;
        DepartureFlightNumber = departureFlightNumber;
        DisplayFlightNumber = displayFlightNumber;
        AircraftId = aircraftId;
        StandId = standId;
        Position = position;
        VisualStatus = visualStatus;
        SizeClass = sizeClass;
        IsHolding = isHolding;
        IsParked = isParked;
        IsLocked = isLocked;
        WaitingReason = waitingReason;
        PenaltyMinutes = penaltyMinutes;
        Opacity = opacity;
    }

    public string RotationId { get; }

    public string ArrivalFlightNumber { get; }

    public string DepartureFlightNumber { get; }

    public string DisplayFlightNumber { get; }

    public string AircraftId { get; }

    public string? StandId { get; }

    public Vector2 Position { get; }

    public BoardFlightVisualStatus VisualStatus { get; }

    public AircraftSizeClass SizeClass { get; }

    public bool IsHolding { get; }

    public bool IsParked { get; }

    public bool IsLocked { get; }

    public string? WaitingReason { get; }

    public int PenaltyMinutes { get; }

    public float Opacity { get; }
}
