using System.Numerics;

namespace AirportTycoon.Game.Runtime;

public sealed class TowerCongestionVisual
{
    public TowerCongestionVisual(string segmentId, Vector2 from, Vector2 to, int aircraftCount, TowerCongestionSeverity severity)
    {
        SegmentId = segmentId;
        From = from;
        To = to;
        AircraftCount = aircraftCount;
        Severity = severity;
    }

    public string SegmentId { get; }

    public Vector2 From { get; }

    public Vector2 To { get; }

    public int AircraftCount { get; }

    public TowerCongestionSeverity Severity { get; }
}
