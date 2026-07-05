namespace AirportTycoon.Game.Runtime;

public sealed class TowerViewState
{
    public TowerViewState(
        IEnumerable<TowerAircraftVisual> aircraft,
        IEnumerable<TowerStandVisual> stands,
        IEnumerable<TowerCongestionVisual> congestions,
        IEnumerable<TowerBusVisual>? buses = null)
    {
        Aircraft = (aircraft ?? throw new ArgumentNullException(nameof(aircraft))).ToArray();
        Stands = (stands ?? throw new ArgumentNullException(nameof(stands))).ToArray();
        Congestions = (congestions ?? throw new ArgumentNullException(nameof(congestions))).ToArray();
        Buses = (buses ?? Array.Empty<TowerBusVisual>()).ToArray();
    }

    public IReadOnlyList<TowerAircraftVisual> Aircraft { get; }

    public IReadOnlyList<TowerStandVisual> Stands { get; }

    public IReadOnlyList<TowerCongestionVisual> Congestions { get; }

    public IReadOnlyList<TowerBusVisual> Buses { get; }
}
