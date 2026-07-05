using System.Numerics;
using AirportTycoon.Core.Simulation;

namespace AirportTycoon.Game.Runtime;

public sealed class TowerStandVisual
{
    public TowerStandVisual(string standId, StandType standType, Vector2 position, string? occupiedFlightNumber, int penaltyMinutes)
    {
        StandId = standId;
        StandType = standType;
        Position = position;
        OccupiedFlightNumber = occupiedFlightNumber;
        PenaltyMinutes = penaltyMinutes;
    }

    public string StandId { get; }

    public StandType StandType { get; }

    public Vector2 Position { get; }

    public string? OccupiedFlightNumber { get; }

    public int PenaltyMinutes { get; }
}
