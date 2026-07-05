using System.Numerics;

namespace AirportTycoon.Game.Runtime;

public sealed class TowerBusVisual
{
    public TowerBusVisual(string tripId, string flightNumber, string standId, string phase, Vector2 position, float progress)
    {
        TripId = tripId ?? throw new ArgumentNullException(nameof(tripId));
        FlightNumber = flightNumber ?? throw new ArgumentNullException(nameof(flightNumber));
        StandId = standId ?? throw new ArgumentNullException(nameof(standId));
        Phase = phase ?? throw new ArgumentNullException(nameof(phase));
        Position = position;
        Progress = progress;
    }

    public string TripId { get; }

    public string FlightNumber { get; }

    public string StandId { get; }

    public string Phase { get; }

    public Vector2 Position { get; }

    public float Progress { get; }
}
