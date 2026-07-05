namespace AirportTycoon.Core.Simulation;

public sealed class BoardBusFleetSnapshot
{
    public BoardBusFleetSnapshot(int fleetCount, int activeBuses, int availableBuses, int queuedTrips)
    {
        FleetCount = fleetCount;
        ActiveBuses = activeBuses;
        AvailableBuses = availableBuses;
        QueuedTrips = queuedTrips;
    }

    public int FleetCount { get; }

    public int ActiveBuses { get; }

    public int AvailableBuses { get; }

    public int QueuedTrips { get; }
}
