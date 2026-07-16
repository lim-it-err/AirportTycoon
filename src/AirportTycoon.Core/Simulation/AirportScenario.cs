namespace AirportTycoon.Core.Simulation;

public sealed class AirportScenario
{
    public AirportScenario(
        string scenarioId,
        string runwayId,
        TimeSpan startTime,
        TimeSpan endTime,
        IEnumerable<FlightRotationPlan> rotations,
        IEnumerable<StandDefinition>? stands = null,
        IEnumerable<AircraftTypeDefinition>? aircraftTypes = null,
        BusFleetDefinition? busFleet = null,
        IEnumerable<RunwayCapacityProfile>? runwayCapacityProfiles = null,
        IEnumerable<RunwayClosureWindow>? runwayClosures = null,
        IEnumerable<GroundStopWindow>? groundStops = null,
        IEnumerable<DiversionRequestDefinition>? diversionRequests = null,
        TimeSpan? curfewTime = null,
        IEnumerable<string>? runways = null)
    {
        if (string.IsNullOrWhiteSpace(scenarioId))
        {
            throw new ArgumentException("시나리오 ID는 비어 있을 수 없습니다.", nameof(scenarioId));
        }

        if (string.IsNullOrWhiteSpace(runwayId))
        {
            throw new ArgumentException("활주로 ID는 비어 있을 수 없습니다.", nameof(runwayId));
        }

        if (endTime <= startTime)
        {
            throw new ArgumentException("시뮬레이션 종료 시각은 시작 시각보다 뒤여야 합니다.", nameof(endTime));
        }

        if (curfewTime.HasValue && curfewTime.Value < startTime)
        {
            throw new ArgumentException("커퓨 시각은 시뮬레이션 시작 시각보다 빠를 수 없습니다.", nameof(curfewTime));
        }

        var runwayList = (runways ?? new[] { runwayId })
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (runwayList.Length == 0)
        {
            throw new ArgumentException("활주로 목록은 하나 이상이어야 합니다.", nameof(runways));
        }

        if (!runwayList.Contains(runwayId, StringComparer.OrdinalIgnoreCase))
        {
            runwayList = new[] { runwayId }.Concat(runwayList).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        ScenarioId = scenarioId;
        RunwayId = runwayId;
        Runways = runwayList;
        StartTime = startTime;
        EndTime = endTime;
        CurfewTime = curfewTime ?? (scenarioId.StartsWith("cju-", StringComparison.OrdinalIgnoreCase) ? null : endTime);
        Rotations = (rotations ?? throw new ArgumentNullException(nameof(rotations))).ToArray();
        Stands = (stands ?? Array.Empty<StandDefinition>()).ToArray();
        AircraftTypes = (aircraftTypes ?? Array.Empty<AircraftTypeDefinition>()).ToArray();
        BusFleet = busFleet;
        RunwayCapacityProfiles = (runwayCapacityProfiles ?? Array.Empty<RunwayCapacityProfile>()).ToArray();
        RunwayClosures = (runwayClosures ?? Array.Empty<RunwayClosureWindow>()).ToArray();
        GroundStops = (groundStops ?? Array.Empty<GroundStopWindow>()).ToArray();
        DiversionRequests = (diversionRequests ?? Array.Empty<DiversionRequestDefinition>()).ToArray();

        var knownRunways = new HashSet<string>(Runways, StringComparer.OrdinalIgnoreCase);
        foreach (var rotation in Rotations)
        {
            ValidateRunwayReference(knownRunways, rotation.RunwayId, nameof(rotation.RunwayId));
            ValidateRunwayReference(knownRunways, rotation.ArrivalRunwayId, nameof(rotation.ArrivalRunwayId));
            ValidateRunwayReference(knownRunways, rotation.DepartureRunwayId, nameof(rotation.DepartureRunwayId));
        }

        foreach (var profile in RunwayCapacityProfiles)
        {
            ValidateRunwayReference(knownRunways, profile.RunwayId, nameof(profile.RunwayId));
        }

        foreach (var closure in RunwayClosures)
        {
            ValidateRunwayReference(knownRunways, closure.RunwayId, nameof(closure.RunwayId));
        }
    }

    private static void ValidateRunwayReference(ISet<string> knownRunways, string? runwayId, string argumentName)
    {
        if (string.IsNullOrWhiteSpace(runwayId))
        {
            return;
        }

        if (!knownRunways.Contains(runwayId))
        {
            throw new ArgumentException($"알 수 없는 활주로 참조입니다: {runwayId}", argumentName);
        }
    }

    public string ScenarioId { get; }

    public string RunwayId { get; }

    public IReadOnlyList<string> Runways { get; }

    public TimeSpan StartTime { get; }

    public TimeSpan EndTime { get; }

    public TimeSpan? CurfewTime { get; }

    public IReadOnlyList<FlightRotationPlan> Rotations { get; }

    public IReadOnlyList<StandDefinition> Stands { get; }

    public IReadOnlyList<AircraftTypeDefinition> AircraftTypes { get; }

    public BusFleetDefinition? BusFleet { get; }

    public IReadOnlyList<RunwayCapacityProfile> RunwayCapacityProfiles { get; }

    public IReadOnlyList<RunwayClosureWindow> RunwayClosures { get; }

    public IReadOnlyList<GroundStopWindow> GroundStops { get; }

    public IReadOnlyList<DiversionRequestDefinition> DiversionRequests { get; }
}
