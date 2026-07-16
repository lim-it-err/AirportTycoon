namespace AirportTycoon.Core.Simulation;

public sealed class BoardSnapshot
{
    public BoardSnapshot(
        string scenarioId,
        string runwayId,
        TimeSpan startTime,
        TimeSpan endTime,
        TimeSpan currentTime,
        IEnumerable<BoardFlightSnapshot> flights,
        IEnumerable<BoardStandSnapshot>? stands = null,
        IEnumerable<BoardStandAllocationSnapshot>? standAllocations = null,
        IEnumerable<BoardWaitingFlightSnapshot>? waitingFlights = null,
        BoardBusFleetSnapshot? busFleet = null,
        TimeSpan? curfewTime = null,
        IEnumerable<string>? runwayIds = null)
    {
        ScenarioId = scenarioId ?? throw new ArgumentNullException(nameof(scenarioId));
        RunwayId = runwayId ?? throw new ArgumentNullException(nameof(runwayId));
        RunwayIds = (runwayIds ?? new[] { runwayId }).ToArray();
        StartTime = startTime;
        EndTime = endTime;
        CurfewTime = curfewTime;
        CurrentTime = currentTime;
        Flights = (flights ?? throw new ArgumentNullException(nameof(flights))).ToArray();
        Stands = (stands ?? Array.Empty<BoardStandSnapshot>()).ToArray();
        StandAllocations = (standAllocations ?? Array.Empty<BoardStandAllocationSnapshot>()).ToArray();
        WaitingFlights = (waitingFlights ?? Array.Empty<BoardWaitingFlightSnapshot>()).ToArray();
        BusFleet = busFleet;
    }

    public string ScenarioId { get; }

    public string RunwayId { get; }

    public IReadOnlyList<string> RunwayIds { get; }

    public TimeSpan StartTime { get; }

    public TimeSpan EndTime { get; }

    public TimeSpan? CurfewTime { get; }

    public TimeSpan CurrentTime { get; }

    public IReadOnlyList<BoardFlightSnapshot> Flights { get; }

    public IReadOnlyList<BoardStandSnapshot> Stands { get; }

    public IReadOnlyList<BoardStandAllocationSnapshot> StandAllocations { get; }

    public IReadOnlyList<BoardWaitingFlightSnapshot> WaitingFlights { get; }

    public BoardBusFleetSnapshot? BusFleet { get; }
}
