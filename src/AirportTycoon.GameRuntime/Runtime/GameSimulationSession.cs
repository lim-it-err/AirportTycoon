using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;

namespace AirportTycoon.Game.Runtime;

public sealed class GameSimulationSession : IDisposable
{
    private readonly string _scenarioPath;
    private readonly string _simLogPath;
    private readonly string _replayPath;
    private readonly InMemorySimEventSink _memorySink;
    private readonly CompositeSimEventSink _sink;
    private readonly ReplayJsonStore _replayStore;
    private readonly M0Simulation _simulation;
    private readonly AirportScenario _scenario;
    private double _pendingRealSeconds;
    private int _deliveredEventCount;
    private SimulationSpeed _resumeSpeed;
    private string? _priorityDepartureFlightNumber;

    public GameSimulationSession(GameSimulationSessionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _simLogPath = options.SimLogPath;
        _replayPath = options.ReplayPath;
        _scenarioPath = options.ScenarioPath;
        _scenario = ReplayScenarioLoader.Load(options.ScenarioPath);
        _memorySink = new InMemorySimEventSink();
        var fileSink = new JsonLinesSimEventSink(_simLogPath);
        _sink = new CompositeSimEventSink(fileSink, _memorySink);
        _replayStore = new ReplayJsonStore(
            _replayPath,
            options.Seed,
            options.ScenarioPath,
            options.InitialSpeed,
            new ReplaySessionMetadata(options.Version, options.ScenePath));
        _simulation = new M0Simulation(
            new ManualSimClock(_scenario.StartTime),
            new SeededRng(options.Seed),
            _scenario,
            _sink,
            _replayStore,
            options.AllowLegacyPostOccupancyStandReassign);
        _resumeSpeed = options.InitialSpeed;
        CurrentSpeed = options.InitialSpeed;

        EmitGameLifecycleEvents(options);
        _simulation.StartSession(options.InitialSpeed);
    }

    public string SimLogPath => _simLogPath;

    public string ReplayPath => _replayPath;

    public string ScenarioPath => _scenarioPath;

    public TimeSpan CurrentTime => _simulation.CurrentTime;

    public TimeSpan EndTime => _scenario.EndTime;

    public AirportScenario Scenario => _scenario;

    public SimulationSpeed CurrentSpeed { get; private set; }

    public bool IsPaused { get; private set; }

    public bool IsComplete => _simulation.IsSessionComplete;

    public BoardSnapshot GetBoardSnapshot()
    {
        return _simulation.GetBoardSnapshot();
    }

    public RecoveryQueueSnapshot BuildRecoveryQueue()
    {
        var snapshot = _simulation.GetBoardSnapshot();
        var horizonEnd = snapshot.CurrentTime + TimeSpan.FromMinutes(30);
        var availableSlots = CountAvailableSlots(snapshot, horizonEnd);
        var candidates = snapshot.Flights
            .Where(flight =>
                flight.OperationType == RunwayOperationType.Departure &&
                flight.Phase != FlightPhase.Departed &&
                flight.Phase != FlightPhase.Diverted &&
                flight.SlotTime <= horizonEnd &&
                (flight.Phase == FlightPhase.ReadyForDeparture ||
                    flight.SlotTime <= snapshot.CurrentTime ||
                    flight.DelayMinutes > 0 ||
                    !string.IsNullOrWhiteSpace(flight.WaitingReason)))
            .Select(flight => new RecoveryQueueItem(
                flight.FlightNumber,
                flight.RotationId,
                flight.SlotTime,
                flight.DelayMinutes,
                Math.Max(0, (int)(snapshot.EndTime - flight.SlotTime).TotalMinutes),
                CountDownstreamRotations(snapshot, flight),
                string.Equals(_priorityDepartureFlightNumber, flight.FlightNumber, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(item => item.CurfewRemainingMinutes)
            .ThenByDescending(item => item.DownstreamFlightCount)
            .ThenByDescending(item => item.DelayMinutes)
            .ThenBy(item => item.CurrentSlot)
            .ToArray();

        return new RecoveryQueueSnapshot(candidates.Length > availableSlots && candidates.Length > 0, availableSlots, candidates);
    }

    public RecoveryQueueResult ConfirmRecoveryQueue(IEnumerable<string> orderedDepartureFlights)
    {
        return _simulation.ConfirmRecoveryQueue(orderedDepartureFlights);
    }

    public RecoveryQueueResult GrantPriorityDeparture(string departureFlightNumber)
    {
        var result = _simulation.GrantPriorityDeparture(departureFlightNumber);
        if (result.Applied)
        {
            _priorityDepartureFlightNumber = departureFlightNumber;
        }

        return result;
    }

    public IReadOnlyList<DiversionRequestSnapshot> GetDiversionRequests()
    {
        return _simulation.GetDiversionRequests();
    }

    public DiversionDecisionResult AcceptDiversion(string requestId)
    {
        return _simulation.AcceptDiversion(requestId);
    }

    public DiversionDecisionResult RejectDiversion(string requestId)
    {
        return _simulation.RejectDiversion(requestId);
    }

    public DaySummary BuildDaySummary()
    {
        return new DaySummaryAggregator().AggregateFile(_simLogPath);
    }

    public void AdvanceFrame(double deltaSeconds)
    {
        if (deltaSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(deltaSeconds), "프레임 시간은 음수일 수 없습니다.");
        }

        if (IsPaused || IsComplete)
        {
            return;
        }

        _pendingRealSeconds += deltaSeconds;
        while (_pendingRealSeconds >= 1.0d && !IsComplete)
        {
            _simulation.AdvanceOneTick(CurrentSpeed);
            _pendingRealSeconds -= 1.0d;
        }
    }

    public void SetSpeed(SimulationSpeed speed)
    {
        if (!IsPaused && CurrentSpeed == speed)
        {
            return;
        }

        CurrentSpeed = speed;
        _resumeSpeed = speed;
        IsPaused = false;
        _replayStore.Record(new ReplayCommand(_simulation.CurrentTime, ReplayCommandType.SetSpeed, speed: speed));
    }

    public void TogglePause()
    {
        if (IsPaused)
        {
            IsPaused = false;
            CurrentSpeed = _resumeSpeed;
            return;
        }

        IsPaused = true;
        _resumeSpeed = CurrentSpeed;
    }

    public IReadOnlyList<SimEventRecord> DrainNewRecords()
    {
        if (_deliveredEventCount >= _memorySink.Records.Count)
        {
            return Array.Empty<SimEventRecord>();
        }

        var records = _memorySink.Records.Skip(_deliveredEventCount).ToArray();
        _deliveredEventCount = _memorySink.Records.Count;
        return records;
    }

    public IReadOnlyList<SimEventRecord> GetRecentRecords(int maxCount)
    {
        if (maxCount <= 0 || _memorySink.Records.Count == 0)
        {
            return Array.Empty<SimEventRecord>();
        }

        return _memorySink.Records
            .Skip(Math.Max(0, _memorySink.Records.Count - maxCount))
            .ToArray();
    }

    public ReassignPreview PreviewReassign(string flightNumber, TimeSpan slotTime)
    {
        return _simulation.PreviewReassignDeep(flightNumber, slotTime);
    }

    public ReassignResult ApplyReassign(string flightNumber, TimeSpan slotTime)
    {
        return _simulation.ReassignSlotDeep(flightNumber, slotTime);
    }

    public ReassignPreview PreviewShiftRotation(string rotationId, int deltaMinutes)
    {
        return _simulation.PreviewShiftRotationDeep(rotationId, deltaMinutes);
    }

    public ReassignResult ApplyShiftRotation(string rotationId, int deltaMinutes)
    {
        return _simulation.ShiftRotationDeep(rotationId, deltaMinutes);
    }

    public ReassignResult ApplyShiftRotationToArrivalSlot(string flightNumber, TimeSpan arrivalSlotTime)
    {
        var snapshot = _simulation.GetBoardSnapshot();
        var selectedFlight = snapshot.Flights.First(flight => string.Equals(flight.FlightNumber, flightNumber, StringComparison.OrdinalIgnoreCase));
        var currentArrival = snapshot.Flights.First(flight =>
            string.Equals(flight.RotationId, selectedFlight.RotationId, StringComparison.OrdinalIgnoreCase) &&
            flight.OperationType == RunwayOperationType.Arrival);
        var deltaMinutes = (int)(arrivalSlotTime - currentArrival.SlotTime).TotalMinutes;
        return _simulation.ShiftRotationDeep(selectedFlight.RotationId, deltaMinutes);
    }

    public StandReassignResult ApplyStandReassign(string flightNumber, string standId)
    {
        return _simulation.ReassignStand(flightNumber, standId);
    }

    public IReadOnlyList<BoardSlotPreview> BuildSlotPreviewMap(string flightNumber)
    {
        var previews = new List<BoardSlotPreview>();
        for (var slot = _scenario.StartTime; slot <= _scenario.EndTime; slot += TimeSpan.FromMinutes(5))
        {
            var preview = _simulation.PreviewReassignDeep(flightNumber, slot);
            previews.Add(new BoardSlotPreview(slot, preview.CanApply, preview.RejectionReason, preview.AffectedFlights));
        }

        return previews;
    }

    public IReadOnlyList<BoardSlotPreview> BuildRotationShiftPreviewMap(string flightNumber)
    {
        var snapshot = _simulation.GetBoardSnapshot();
        var selectedFlight = snapshot.Flights.First(flight => string.Equals(flight.FlightNumber, flightNumber, StringComparison.OrdinalIgnoreCase));
        var currentArrival = snapshot.Flights.First(flight =>
            string.Equals(flight.RotationId, selectedFlight.RotationId, StringComparison.OrdinalIgnoreCase) &&
            flight.OperationType == RunwayOperationType.Arrival);
        var previews = new List<BoardSlotPreview>();
        for (var slot = _scenario.StartTime; slot <= _scenario.EndTime; slot += TimeSpan.FromMinutes(5))
        {
            var deltaMinutes = (int)(slot - currentArrival.SlotTime).TotalMinutes;
            var preview = _simulation.PreviewShiftRotationDeep(selectedFlight.RotationId, deltaMinutes);
            previews.Add(new BoardSlotPreview(slot, preview.CanApply, preview.RejectionReason, preview.AffectedFlights));
        }

        return previews;
    }

    public IReadOnlyList<StandReassignPreview> BuildStandPreviewMap(string flightNumber)
    {
        return _scenario.Stands
            .Select(stand => _simulation.PreviewStandReassign(flightNumber, stand.StandId))
            .ToArray();
    }

    private int CountAvailableSlots(BoardSnapshot snapshot, TimeSpan horizonEnd)
    {
        var occupiedSlots = snapshot.Flights
            .Where(flight => flight.SlotTime > snapshot.CurrentTime && flight.SlotTime <= horizonEnd)
            .Select(flight => flight.SlotTime)
            .ToHashSet();
        var count = 0;
        for (var slot = RoundUpToSlot(snapshot.CurrentTime + TimeSpan.FromMinutes(5)); slot <= horizonEnd; slot += TimeSpan.FromMinutes(5))
        {
            if (!occupiedSlots.Contains(slot) && !_scenario.RunwayClosures.Any(closure => slot >= closure.StartTime && slot < closure.EndTime))
            {
                count++;
            }
        }

        return count;
    }

    private static int CountDownstreamRotations(BoardSnapshot snapshot, BoardFlightSnapshot departure)
    {
        return snapshot.Flights
            .Where(flight =>
                string.Equals(flight.AircraftId, departure.AircraftId, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(flight.RotationId, departure.RotationId, StringComparison.OrdinalIgnoreCase) &&
                flight.SlotTime > departure.SlotTime)
            .Select(flight => flight.RotationId)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
    }

    private static TimeSpan RoundUpToSlot(TimeSpan value)
    {
        var slotTicks = TimeSpan.FromMinutes(5).Ticks;
        var roundedTicks = ((value.Ticks + slotTicks - 1) / slotTicks) * slotTicks;
        return TimeSpan.FromTicks(roundedTicks);
    }

    public void Dispose()
    {
        _sink.Dispose();
    }

    public static GameSimulationSessionOptions CreateDefaultOptions(string projectRoot, string logsRoot, string scenePath, string version)
    {
        if (string.IsNullOrWhiteSpace(projectRoot))
        {
            throw new ArgumentException("프로젝트 루트는 비어 있을 수 없습니다.", nameof(projectRoot));
        }

        if (string.IsNullOrWhiteSpace(logsRoot))
        {
            throw new ArgumentException("로그 루트는 비어 있을 수 없습니다.", nameof(logsRoot));
        }

        var sessionId = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff");
        var sessionDirectory = SessionLogPaths.CreateSessionDirectory(logsRoot, sessionId);
        var scenarioPath = ResolveScenarioPath(projectRoot);

        return new GameSimulationSessionOptions(
            scenarioPath,
            Path.Combine(sessionDirectory, "sim.jsonl"),
            Path.Combine(sessionDirectory, "replay.json"),
            scenePath,
            version,
            seed: 20260705,
            initialSpeed: SimulationSpeed.OneX,
            allowLegacyPostOccupancyStandReassign: false);
    }

    private static string ResolveScenarioPath(string projectRoot)
    {
        var scenarioOverride = Environment.GetEnvironmentVariable("AIRPORTTYCOON_SCENARIO_PATH");
        if (!string.IsNullOrWhiteSpace(scenarioOverride))
        {
            var resolvedOverride = Path.IsPathRooted(scenarioOverride)
                ? scenarioOverride
                : Path.GetFullPath(Path.Combine(projectRoot, scenarioOverride));

            if (!File.Exists(resolvedOverride))
            {
                throw new FileNotFoundException("지정한 시나리오 파일을 찾지 못했습니다.", resolvedOverride);
            }

            return resolvedOverride;
        }

        var gmpPath = Path.Combine(projectRoot, "data", "scenarios", "gmp-day1.json");
        if (File.Exists(gmpPath))
        {
            return gmpPath;
        }

        var fallbackPath = Path.Combine(projectRoot, "data", "scenarios", "m0-basic.json");
        if (File.Exists(fallbackPath))
        {
            return fallbackPath;
        }

        throw new FileNotFoundException("기본 시나리오 파일을 찾지 못했습니다.", gmpPath);
    }

    private void EmitGameLifecycleEvents(GameSimulationSessionOptions options)
    {
        _sink.Emit(new SimEvent(
            _scenario.StartTime,
            "SessionStarted",
            new[]
            {
                SimEventField.FromValue("version", options.Version),
                SimEventField.FromValue("scene", options.ScenePath),
                SimEventField.FromValue("scenario", _scenario.ScenarioId),
                SimEventField.FromValue("seed", options.Seed),
            }));

        _sink.Emit(new SimEvent(
            _scenario.StartTime,
            "GameBooted",
            new[]
            {
                SimEventField.FromValue("version", options.Version),
                SimEventField.FromValue("scene", options.ScenePath),
            }));
    }
}

public sealed class GameSimulationSessionOptions
{
    public GameSimulationSessionOptions(
        string scenarioPath,
        string simLogPath,
        string replayPath,
        string scenePath,
        string version,
        int seed,
        SimulationSpeed initialSpeed,
        bool allowLegacyPostOccupancyStandReassign = false)
    {
        if (string.IsNullOrWhiteSpace(scenarioPath))
        {
            throw new ArgumentException("시나리오 경로는 비어 있을 수 없습니다.", nameof(scenarioPath));
        }

        if (string.IsNullOrWhiteSpace(simLogPath))
        {
            throw new ArgumentException("sim 로그 경로는 비어 있을 수 없습니다.", nameof(simLogPath));
        }

        if (string.IsNullOrWhiteSpace(replayPath))
        {
            throw new ArgumentException("replay 경로는 비어 있을 수 없습니다.", nameof(replayPath));
        }

        if (string.IsNullOrWhiteSpace(scenePath))
        {
            throw new ArgumentException("씬 경로는 비어 있을 수 없습니다.", nameof(scenePath));
        }

        if (string.IsNullOrWhiteSpace(version))
        {
            throw new ArgumentException("버전은 비어 있을 수 없습니다.", nameof(version));
        }

        ScenarioPath = scenarioPath;
        SimLogPath = simLogPath;
        ReplayPath = replayPath;
        ScenePath = scenePath;
        Version = version;
        Seed = seed;
        InitialSpeed = initialSpeed;
        AllowLegacyPostOccupancyStandReassign = allowLegacyPostOccupancyStandReassign;
    }

    public string ScenarioPath { get; }

    public string SimLogPath { get; }

    public string ReplayPath { get; }

    public string ScenePath { get; }

    public string Version { get; }

    public int Seed { get; }

    public SimulationSpeed InitialSpeed { get; }

    public bool AllowLegacyPostOccupancyStandReassign { get; }
}
