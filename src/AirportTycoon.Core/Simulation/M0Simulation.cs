using AirportTycoon.Core.Abstractions;
using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;

namespace AirportTycoon.Core.Simulation;

public sealed class M0Simulation
{
    private readonly ISimClock _clock;
    private readonly AirportScenario _scenario;
    private readonly ISimEventSink _eventSink;
    private readonly IReplayCommandSink? _replayCommandSink;
    private readonly List<FlightRotationState> _rotationStates;
    private readonly RunwaySlotTable _slotTable;
    private readonly Dictionary<string, StandDefinition> _standsById;
    private readonly Dictionary<string, AircraftTypeDefinition> _aircraftTypesById;
    private readonly bool _allowLegacyPostOccupancyStandReassign;
    private bool _sessionStarted;
    private bool _sessionFinished;

    public M0Simulation(ISimClock clock, IRng rng, AirportScenario scenario, ISimEventSink eventSink, IReplayCommandSink? replayCommandSink = null, bool allowLegacyPostOccupancyStandReassign = false)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        if (_clock.CurrentTime != scenario.StartTime)
        {
            throw new ArgumentException("시뮬레이션 시계는 시나리오 시작 시각과 일치해야 합니다.", nameof(clock));
        }

        var random = rng ?? throw new ArgumentNullException(nameof(rng));
        _scenario = scenario ?? throw new ArgumentNullException(nameof(scenario));
        _eventSink = eventSink ?? throw new ArgumentNullException(nameof(eventSink));
        _replayCommandSink = replayCommandSink;
        _allowLegacyPostOccupancyStandReassign = allowLegacyPostOccupancyStandReassign;
        _slotTable = new RunwaySlotTable(scenario.RunwayId, eventSink);
        _standsById = scenario.Stands.ToDictionary(stand => stand.StandId, StringComparer.OrdinalIgnoreCase);
        _aircraftTypesById = scenario.AircraftTypes.ToDictionary(type => type.TypeId, StringComparer.OrdinalIgnoreCase);
        _rotationStates = scenario.Rotations
            .Select(plan => new FlightRotationState(plan, ResolveArrivalDelayMinutes(plan, random)))
            .OrderBy(state => state.Plan.ArrivalSlotTime)
            .ToList();

        InitializeSlotAssignments();
        InitializePlannedStandAssignments();
    }

    public void Run(SimulationSpeed speed)
    {
        StartSession(speed);

        while (!_sessionFinished)
        {
            AdvanceOneTick(speed);
        }
    }

    public void StartSession(SimulationSpeed speed)
    {
        if (_sessionStarted)
        {
            return;
        }

        _sessionStarted = true;
        var tickDuration = speed.ToTickDuration();
        EmitEvent("SimulationStarted", new[]
        {
            SimEventField.FromString("scenario", _scenario.ScenarioId),
            SimEventField.FromNumber("speed", (int)speed),
            SimEventField.FromString("tickSize", tickDuration.ToString(@"hh\:mm")),
        });

        ProcessCurrentTime();
        TryFinishSession();
    }

    public void AdvanceOneTick(SimulationSpeed speed)
    {
        if (_sessionFinished)
        {
            return;
        }

        if (!_sessionStarted)
        {
            StartSession(speed);
            if (_sessionFinished)
            {
                return;
            }
        }

        _clock.Advance(speed.ToTickDuration());
        ProcessCurrentTime();
        TryFinishSession();
    }

    public bool IsSessionComplete => _sessionFinished;

    public TimeSpan CurrentTime => _clock.CurrentTime;

    public void AdvanceBy(TimeSpan delta)
    {
        if (delta < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(delta), "시뮬레이션 시간은 뒤로 흐를 수 없습니다.");
        }

        if (delta == TimeSpan.Zero)
        {
            ProcessCurrentTime();
            return;
        }

        _clock.Advance(delta);
        ProcessCurrentTime();
    }

    public ReassignPreview PreviewReassign(string flightNumber, TimeSpan newSlotTime)
    {
        var rotationState = FindRotationState(flightNumber);
        var evaluation = EvaluateReassignment(rotationState, flightNumber, newSlotTime);
        return new ReassignPreview(evaluation.CanApply, evaluation.RejectionReason, evaluation.AffectedFlights);
    }

    public ReassignResult ReassignSlot(string flightNumber, TimeSpan newSlotTime)
    {
        _replayCommandSink?.Record(new ReplayCommand(_clock.CurrentTime, ReplayCommandType.ReassignSlot, flightNumber, newSlotTime));

        var rotationState = FindRotationState(flightNumber);
        var evaluation = EvaluateReassignment(rotationState, flightNumber, newSlotTime);
        if (!evaluation.CanApply)
        {
            EmitReassignmentRejected(flightNumber, newSlotTime, evaluation.RejectionReason ?? "재배정이 거부되었습니다.");
            return new ReassignResult(false, evaluation.RejectionReason, evaluation.AffectedFlights);
        }

        if (!_slotTable.TryReassign(flightNumber, newSlotTime, _clock.CurrentTime, out var rejectionReason))
        {
            return new ReassignResult(false, rejectionReason, evaluation.AffectedFlights);
        }

        if (IsArrivalFlight(rotationState, flightNumber))
        {
            rotationState.AssignedArrivalSlotTime = newSlotTime;
            TryEmitPredictedTurnaroundWarning(rotationState);
        }

        EmitEvent("SlotReassigned", new[]
        {
            SimEventField.FromString("flight", flightNumber),
            SimEventField.FromString("runway", _scenario.RunwayId),
            SimEventField.FromString("slot", newSlotTime.ToString(@"hh\:mm")),
        });

        return new ReassignResult(true, null, evaluation.AffectedFlights);
    }

    public StandReassignResult ReassignStand(string flightNumber, string standId)
    {
        _replayCommandSink?.Record(new ReplayCommand(_clock.CurrentTime, ReplayCommandType.ReassignStand, flightNumber, standId: standId));

        if (_standsById.Count == 0)
        {
            const string reason = "이 시나리오에는 스탠드 구성이 없습니다.";
            EmitStandAssignmentRejected(flightNumber, standId, reason);
            return new StandReassignResult(false, reason, null, 0);
        }

        var state = FindRotationState(flightNumber);
        if (!_standsById.TryGetValue(standId, out var stand))
        {
            var reason = $"알 수 없는 스탠드입니다: {standId}";
            EmitStandAssignmentRejected(flightNumber, standId, reason);
            return new StandReassignResult(false, reason, null, 0);
        }

        if (state.Phase == FlightPhase.Departed)
        {
            const string reason = "이미 출발한 항공편에는 스탠드를 재배정할 수 없습니다.";
            EmitStandAssignmentRejected(flightNumber, standId, reason);
            return new StandReassignResult(false, reason, null, 0);
        }

        if (HasStandOccupancyStarted(state) && !_allowLegacyPostOccupancyStandReassign)
        {
            const string reason = "이미 점유가 시작된 스탠드는 재배정할 수 없습니다.";
            EmitStandReassignRejected(flightNumber, standId, "AlreadyOccupied");
            return new StandReassignResult(false, reason, null, 0);
        }

        if (state.Phase == FlightPhase.Scheduled)
        {
            state.PreferredStandId = stand.StandId;
            EmitStandAssigned(state, stand, GetStandPenaltyMinutes(state, stand), "ManualPreference");
            return new StandReassignResult(true, null, stand.StandId, GetStandPenaltyMinutes(state, stand));
        }

        if (state.Phase == FlightPhase.Landed && IsStandOccupiedByAnother(state, stand.StandId))
        {
            var reason = $"이미 다른 기체가 스탠드를 점유 중입니다: {stand.StandId}";
            EmitStandAssignmentRejected(flightNumber, standId, reason);
            return new StandReassignResult(false, reason, null, 0);
        }

        if (string.Equals(state.CurrentStandId, stand.StandId, StringComparison.OrdinalIgnoreCase))
        {
            state.PreferredStandId = stand.StandId;
            return new StandReassignResult(true, null, stand.StandId, state.CurrentStandPenaltyMinutes);
        }

        if (IsStandOccupiedByAnother(state, stand.StandId))
        {
            var reason = $"이미 다른 기체가 스탠드를 점유 중입니다: {stand.StandId}";
            EmitStandAssignmentRejected(flightNumber, standId, reason);
            return new StandReassignResult(false, reason, null, 0);
        }

        if (!string.IsNullOrWhiteSpace(state.CurrentStandId) &&
            _standsById.TryGetValue(state.CurrentStandId, out var previousStand))
        {
            EmitStandReleased(state, previousStand, "Manual");
        }

        ApplyStandAssignment(state, stand, "Manual");

        if (state.Phase == FlightPhase.Landed)
        {
            StartTurnaround(state, _clock.CurrentTime);
        }
        else if (state.Phase == FlightPhase.TurnAround)
        {
            ProcessRotation(state);
        }

        return new StandReassignResult(true, null, stand.StandId, state.CurrentStandPenaltyMinutes);
    }

    public StandReassignPreview PreviewStandReassign(string flightNumber, string standId)
    {
        if (_standsById.Count == 0)
        {
            return new StandReassignPreview(standId, false, "이 시나리오에는 스탠드 구성이 없습니다.", 0);
        }

        var state = FindRotationState(flightNumber);
        if (!_standsById.TryGetValue(standId, out var stand))
        {
            return new StandReassignPreview(standId, false, $"알 수 없는 스탠드입니다: {standId}", 0);
        }

        if (state.Phase == FlightPhase.Departed)
        {
            return new StandReassignPreview(standId, false, "이미 출발한 항공편에는 스탠드를 재배정할 수 없습니다.", 0);
        }

        if (HasStandOccupancyStarted(state) && !_allowLegacyPostOccupancyStandReassign)
        {
            return new StandReassignPreview(standId, false, "이미 점유가 시작된 스탠드는 재배정할 수 없습니다.", 0);
        }

        if (state.Phase == FlightPhase.Landed && IsStandOccupiedByAnother(state, stand.StandId))
        {
            return new StandReassignPreview(standId, false, $"이미 다른 기체가 스탠드를 점유 중입니다: {stand.StandId}", 0);
        }

        return new StandReassignPreview(standId, true, null, GetStandPenaltyMinutes(state, stand));
    }

    public BoardSnapshot GetBoardSnapshot()
    {
        var flights = new List<BoardFlightSnapshot>(_rotationStates.Count * 2);
        var stands = new List<BoardStandSnapshot>(_scenario.Stands.Count);
        var standAllocations = new List<BoardStandAllocationSnapshot>(_rotationStates.Count);
        var waitingFlights = new List<BoardWaitingFlightSnapshot>();
        foreach (var state in _rotationStates)
        {
            flights.Add(BuildArrivalSnapshot(state));
            flights.Add(BuildDepartureSnapshot(state));
            if (state.Phase == FlightPhase.Landed && string.IsNullOrWhiteSpace(state.CurrentStandId))
            {
                waitingFlights.Add(new BoardWaitingFlightSnapshot(
                    state.Plan.RotationId,
                    state.Plan.ArrivalFlightNumber,
                    state.Plan.DepartureFlightNumber,
                    state.Plan.AircraftId,
                    "게이트 대기"));
            }

            var standId = state.CurrentStandId ?? state.PreferredStandId;
            if (!string.IsNullOrWhiteSpace(standId) &&
                _standsById.TryGetValue(standId, out var allocationStand))
            {
                var occupiedFrom = GetDisplayedStandStartTime(state);
                var occupiedUntil = GetDisplayedStandEndTime(state, GetStandPenaltyMinutes(state, allocationStand));
                var totalMinutes = Math.Max(1.0, (occupiedUntil - occupiedFrom).TotalMinutes);
                var progress = HasStandOccupancyStarted(state)
                    ? Math.Clamp((float)((_clock.CurrentTime - occupiedFrom).TotalMinutes / totalMinutes), 0.0f, 1.0f)
                    : 0.0f;

                standAllocations.Add(new BoardStandAllocationSnapshot(
                    standId,
                    allocationStand.Type,
                    state.Plan.RotationId,
                    state.Plan.ArrivalFlightNumber,
                    state.Plan.DepartureFlightNumber,
                    state.Plan.AircraftId,
                    occupiedFrom,
                    occupiedUntil,
                    progress,
                    GetStandPenaltyMinutes(state, allocationStand),
                    HasStandOccupancyStarted(state)));
            }
        }

        foreach (var stand in _scenario.Stands)
        {
            var occupiedState = _rotationStates.FirstOrDefault(state => string.Equals(state.CurrentStandId, stand.StandId, StringComparison.OrdinalIgnoreCase));
            if (occupiedState is null)
            {
                stands.Add(new BoardStandSnapshot(stand.StandId, stand.Type, null, null, null, null, null, null, 0.0f, 0));
                continue;
            }

            var occupiedFrom = occupiedState.StandAssignedAt ?? occupiedState.ActualArrivalTime;
            var occupiedUntil = _slotTable.GetAssignedSlot(occupiedState.Plan.DepartureFlightNumber) ?? occupiedState.ReadyForDepartureTime;
            var total = Math.Max(1.0, (occupiedUntil - occupiedFrom).TotalMinutes);
            var progress = Math.Clamp((float)((_clock.CurrentTime - occupiedFrom).TotalMinutes / total), 0.0f, 1.0f);

            stands.Add(new BoardStandSnapshot(
                stand.StandId,
                stand.Type,
                occupiedState.Plan.RotationId,
                occupiedState.Plan.ArrivalFlightNumber,
                occupiedState.Plan.DepartureFlightNumber,
                occupiedState.Plan.AircraftId,
                occupiedFrom,
                occupiedUntil,
                progress,
                occupiedState.CurrentStandPenaltyMinutes));
        }

        return new BoardSnapshot(
            _scenario.ScenarioId,
            _scenario.RunwayId,
            _scenario.StartTime,
            _scenario.EndTime,
            _clock.CurrentTime,
            flights.OrderBy(flight => flight.SlotTime).ThenBy(flight => flight.OperationType),
            stands,
            standAllocations.OrderBy(allocation => allocation.StandId, StringComparer.OrdinalIgnoreCase).ThenBy(allocation => allocation.OccupiedFromTime),
            waitingFlights);
    }

    private static int ResolveArrivalDelayMinutes(FlightRotationPlan plan, IRng rng)
    {
        if (plan.RandomArrivalDelayMaxMinutes <= 0)
        {
            return plan.PlannedArrivalDelayMinutes;
        }

        return plan.PlannedArrivalDelayMinutes + rng.NextInt(0, plan.RandomArrivalDelayMaxMinutes + 1);
    }

    private void InitializeSlotAssignments()
    {
        foreach (var rotation in _rotationStates)
        {
            AssignSlotOrThrow(rotation.Plan.ArrivalFlightNumber, rotation.Plan.ArrivalSlotTime, RunwayOperationType.Arrival);

            if (rotation.Plan.DepartureSlotTime.HasValue)
            {
                AssignSlotOrThrow(rotation.Plan.DepartureFlightNumber, rotation.Plan.DepartureSlotTime.Value, RunwayOperationType.Departure);
            }
        }
    }

    private void InitializePlannedStandAssignments()
    {
        if (!HasStandModel)
        {
            return;
        }

        foreach (var state in _rotationStates)
        {
            var selection = SelectPlannedStand(state);
            if (selection is null)
            {
                continue;
            }

            state.PreferredStandId = selection.Stand.StandId;
            EmitStandAssigned(state, selection.Stand, selection.PenaltyMinutes, "Planned");
        }
    }

    private void AssignSlotOrThrow(string flightNumber, TimeSpan slotTime, RunwayOperationType operationType)
    {
        if (!_slotTable.TryAssign(flightNumber, slotTime, operationType, _scenario.StartTime, out var rejectionReason))
        {
            throw new InvalidOperationException(rejectionReason);
        }

        EmitEvent("SlotAssigned", new[]
        {
            SimEventField.FromString("flight", flightNumber),
            SimEventField.FromString("runway", _scenario.RunwayId),
            SimEventField.FromString("slot", slotTime.ToString(@"hh\:mm")),
            SimEventField.FromString("operation", operationType.ToString()),
        });
    }

    private void ProcessCurrentTime()
    {
        foreach (var state in _rotationStates)
        {
            ProcessRotation(state);
        }
    }

    private void ProcessRotation(FlightRotationState state)
    {
        var keepProcessing = true;
        while (keepProcessing)
        {
            keepProcessing = false;
            TryInjectLateInboundDelay(state);
            var departureSlot = _slotTable.GetAssignedSlot(state.Plan.DepartureFlightNumber);

            switch (state.Phase)
            {
                case FlightPhase.Scheduled:
                    if (_clock.CurrentTime >= state.ActualArrivalTime)
                    {
                        state.Phase = FlightPhase.Landed;
                        EmitEvent("AircraftLanded", new[]
                        {
                            SimEventField.FromString("flight", state.Plan.ArrivalFlightNumber),
                            SimEventField.FromString("aircraft", state.Plan.AircraftId),
                            SimEventField.FromString("runway", _scenario.RunwayId),
                            SimEventField.FromString("slot", state.AssignedArrivalSlotTime.ToString(@"hh\:mm")),
                            SimEventField.FromNumber("delayMin", state.CurrentArrivalDelayMinutes),
                        });

                        if (!HasStandModel || TryAutoAssignStand(state))
                        {
                            StartTurnaround(state, state.ActualArrivalTime);
                            keepProcessing = true;
                        }
                    }

                    break;

                case FlightPhase.Landed:
                    if (!HasStandModel)
                    {
                        StartTurnaround(state, state.ActualArrivalTime);
                        keepProcessing = true;
                        break;
                    }

                    if (TryAutoAssignStand(state))
                    {
                        StartTurnaround(state, _clock.CurrentTime);
                        keepProcessing = true;
                    }

                    break;

                case FlightPhase.TurnAround:
                    if (!state.TurnaroundWarningEmitted &&
                        departureSlot.HasValue &&
                        departureSlot.Value < state.ReadyForDepartureTime)
                    {
                        state.TurnaroundWarningEmitted = true;
                        EmitEvent("TurnAroundWarning", new[]
                        {
                            SimEventField.FromString("level", "WARN"),
                            SimEventField.FromString("arrivalFlight", state.Plan.ArrivalFlightNumber),
                            SimEventField.FromString("departureFlight", state.Plan.DepartureFlightNumber),
                            SimEventField.FromString("aircraft", state.Plan.AircraftId),
                            SimEventField.FromString("slot", departureSlot.Value.ToString(@"hh\:mm")),
                            SimEventField.FromString("readyAt", state.ReadyForDepartureTime.ToString(@"hh\:mm")),
                            SimEventField.FromNumber("minimumTurnaroundMin", state.Plan.MinimumTurnaroundMinutes),
                            SimEventField.FromNumber("penaltyMin", state.CurrentStandPenaltyMinutes),
                        });
                    }

                    if (_clock.CurrentTime >= state.ReadyForDepartureTime)
                    {
                        state.Phase = FlightPhase.ReadyForDeparture;
                        EmitEvent("ReadyForDeparture", new[]
                        {
                            SimEventField.FromString("flight", state.Plan.DepartureFlightNumber),
                            SimEventField.FromString("aircraft", state.Plan.AircraftId),
                            SimEventField.FromString("readyAt", state.ReadyForDepartureTime.ToString(@"hh\:mm")),
                            SimEventField.FromNumber("penaltyMin", state.CurrentStandPenaltyMinutes),
                        });
                        keepProcessing = true;
                    }

                    break;

                case FlightPhase.ReadyForDeparture:
                    if (!departureSlot.HasValue)
                    {
                        if (!state.MissingDepartureSlotHoldEmitted)
                        {
                            state.MissingDepartureSlotHoldEmitted = true;
                            EmitEvent("TaxiHold", new[]
                            {
                                SimEventField.FromString("flight", state.Plan.DepartureFlightNumber),
                                SimEventField.FromString("aircraft", state.Plan.AircraftId),
                                SimEventField.FromString("reason", "NoDepartureSlot"),
                            });
                        }

                        return;
                    }

                    if (_clock.CurrentTime >= departureSlot.Value)
                    {
                        state.Phase = FlightPhase.Departed;
                        EmitEvent("AircraftDeparted", new[]
                        {
                            SimEventField.FromString("flight", state.Plan.DepartureFlightNumber),
                            SimEventField.FromString("aircraft", state.Plan.AircraftId),
                            SimEventField.FromString("runway", _scenario.RunwayId),
                            SimEventField.FromString("slot", departureSlot.Value.ToString(@"hh\:mm")),
                        });

                        ReleaseStand(state, "Departure");
                    }

                    break;
            }
        }
    }

    private bool HasStandModel => _standsById.Count > 0;

    private void EmitEvent(string type, IEnumerable<SimEventField> fields)
    {
        _eventSink.Emit(new SimEvent(_clock.CurrentTime, type, fields));
    }

    private void TryFinishSession()
    {
        if (_sessionFinished || _clock.CurrentTime < _scenario.EndTime)
        {
            return;
        }

        _sessionFinished = true;
        EmitEvent("SimulationFinished", new[]
        {
            SimEventField.FromString("scenario", _scenario.ScenarioId),
            SimEventField.FromNumber("departedCount", _rotationStates.Count(state => state.Phase == FlightPhase.Departed)),
            SimEventField.FromNumber("rotationCount", _rotationStates.Count),
        });
    }

    private void EmitReassignmentRejected(string flightNumber, TimeSpan slotTime, string rejectionReason)
    {
        EmitEvent("SlotAssignmentRejected", new[]
        {
            SimEventField.FromString("level", "ERROR"),
            SimEventField.FromString("flight", flightNumber),
            SimEventField.FromString("runway", _scenario.RunwayId),
            SimEventField.FromString("slot", slotTime.ToString(@"hh\:mm")),
            SimEventField.FromString("reason", rejectionReason),
        });
    }

    private void EmitStandAssignmentRejected(string flightNumber, string standId, string rejectionReason)
    {
        EmitEvent("StandAssignmentRejected", new[]
        {
            SimEventField.FromString("level", "ERROR"),
            SimEventField.FromString("flight", flightNumber),
            SimEventField.FromString("stand", standId),
            SimEventField.FromString("reason", rejectionReason),
        });
    }

    private void EmitStandReassignRejected(string flightNumber, string standId, string reasonCode)
    {
        EmitEvent("StandReassignRejected", new[]
        {
            SimEventField.FromString("flight", flightNumber),
            SimEventField.FromString("stand", standId),
            SimEventField.FromString("reason", reasonCode),
        });
    }

    private FlightRotationState FindRotationState(string flightNumber)
    {
        var rotationState = _rotationStates.SingleOrDefault(state =>
            string.Equals(state.Plan.ArrivalFlightNumber, flightNumber, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(state.Plan.DepartureFlightNumber, flightNumber, StringComparison.OrdinalIgnoreCase));

        if (rotationState is null)
        {
            throw new InvalidOperationException($"알 수 없는 항공편입니다: {flightNumber}");
        }

        return rotationState;
    }

    private static bool IsArrivalFlight(FlightRotationState state, string flightNumber)
    {
        return string.Equals(state.Plan.ArrivalFlightNumber, flightNumber, StringComparison.OrdinalIgnoreCase);
    }

    private ReassignmentEvaluation EvaluateReassignment(FlightRotationState state, string flightNumber, TimeSpan newSlotTime)
    {
        var affectedFlights = BuildAffectedFlights(state, flightNumber, newSlotTime);

        if (newSlotTime > _scenario.EndTime)
        {
            return new ReassignmentEvaluation(false, "커퓨 또는 시나리오 종료 시각 이후 슬롯입니다.", affectedFlights);
        }

        if (!_slotTable.CanReassign(flightNumber, newSlotTime, out var rejectionReason))
        {
            return new ReassignmentEvaluation(false, rejectionReason, affectedFlights);
        }

        if (IsArrivalFlight(state, flightNumber))
        {
            var projectedReady = newSlotTime + TimeSpan.FromMinutes(state.CurrentArrivalDelayMinutes + GetProjectedTurnaroundPenaltyMinutes(state) + state.Plan.MinimumTurnaroundMinutes);
            var departureSlot = _slotTable.GetAssignedSlot(state.Plan.DepartureFlightNumber);
            if (departureSlot.HasValue && departureSlot.Value < projectedReady)
            {
                return new ReassignmentEvaluation(false, "기체 연결 턴어라운드 최소 시간 위반입니다.", affectedFlights);
            }
        }
        else if (newSlotTime < state.ReadyForDepartureTime)
        {
            return new ReassignmentEvaluation(false, "기체 연결 턴어라운드 최소 시간 위반입니다.", affectedFlights);
        }

        return new ReassignmentEvaluation(true, null, affectedFlights);
    }

    private IReadOnlyList<ReassignAffectedFlight> BuildAffectedFlights(FlightRotationState state, string flightNumber, TimeSpan newSlotTime)
    {
        var currentArrivalDelay = state.CurrentArrivalDelayMinutes;
        var currentDepartureSlot = _slotTable.GetAssignedSlot(state.Plan.DepartureFlightNumber);
        var currentDepartureDelay = CalculateDepartureDelayMinutes(state.ReadyForDepartureTime, currentDepartureSlot);

        var previewArrivalSlot = state.AssignedArrivalSlotTime;
        var previewDepartureSlot = currentDepartureSlot;
        var projectedPenaltyMinutes = GetProjectedTurnaroundPenaltyMinutes(state);

        if (IsArrivalFlight(state, flightNumber))
        {
            previewArrivalSlot = newSlotTime;
        }
        else
        {
            previewDepartureSlot = newSlotTime;
        }

        var previewReady = previewArrivalSlot + TimeSpan.FromMinutes(state.CurrentArrivalDelayMinutes + state.Plan.MinimumTurnaroundMinutes + projectedPenaltyMinutes);
        var previewDepartureDelay = CalculateDepartureDelayMinutes(previewReady, previewDepartureSlot);

        return new[]
        {
            new ReassignAffectedFlight(
                state.Plan.ArrivalFlightNumber,
                0,
                currentArrivalDelay),
            new ReassignAffectedFlight(
                state.Plan.DepartureFlightNumber,
                previewDepartureDelay - currentDepartureDelay,
                previewDepartureDelay),
        };
    }

    private static int CalculateDepartureDelayMinutes(TimeSpan readyForDepartureTime, TimeSpan? departureSlot)
    {
        if (!departureSlot.HasValue)
        {
            return 0;
        }

        return Math.Max(0, (int)(readyForDepartureTime - departureSlot.Value).TotalMinutes);
    }

    private BoardFlightSnapshot BuildArrivalSnapshot(FlightRotationState state)
    {
        var delayMinutes = state.CurrentArrivalDelayMinutes;
        var visualStatus = state.Phase == FlightPhase.Scheduled
            ? GetDelayVisualStatus(delayMinutes)
            : BoardFlightVisualStatus.Done;

        var statusText = state.Phase switch
        {
            FlightPhase.Scheduled when delayMinutes >= 15 => $"도착 지연 +{delayMinutes}m",
            FlightPhase.Scheduled when delayMinutes > 0 => $"도착 지연 +{delayMinutes}m",
            FlightPhase.Landed when HasStandModel && string.IsNullOrWhiteSpace(state.CurrentStandId) => "게이트 대기",
            FlightPhase.Scheduled => "도착 예정",
            _ => "도착 완료",
        };

        return new BoardFlightSnapshot(
            state.Plan.RotationId,
            state.Plan.AircraftId,
            state.Plan.ArrivalFlightNumber,
            state.Plan.DepartureFlightNumber,
            _scenario.RunwayId,
            RunwayOperationType.Arrival,
            state.AssignedArrivalSlotTime,
            state.Phase,
            visualStatus,
            delayMinutes,
            state.Phase != FlightPhase.Scheduled,
            statusText,
            waitingReason: state.Phase == FlightPhase.Landed && string.IsNullOrWhiteSpace(state.CurrentStandId) ? "게이트 대기" : null,
            expectedWaitMinutes: null);
    }

    private BoardFlightSnapshot BuildDepartureSnapshot(FlightRotationState state)
    {
        var departureSlot = _slotTable.GetAssignedSlot(state.Plan.DepartureFlightNumber);
        var delayMinutes = CalculateDepartureDelayMinutes(state.ReadyForDepartureTime, departureSlot);
        var waitingReason = GetWaitingReason(state, departureSlot);
        var expectedWaitMinutes = GetExpectedWaitMinutes(state, departureSlot, waitingReason);
        var visualStatus = GetDepartureVisualStatus(state, departureSlot, delayMinutes, waitingReason);

        return new BoardFlightSnapshot(
            state.Plan.RotationId,
            state.Plan.AircraftId,
            state.Plan.DepartureFlightNumber,
            state.Plan.ArrivalFlightNumber,
            _scenario.RunwayId,
            RunwayOperationType.Departure,
            departureSlot ?? state.Plan.DepartureSlotTime ?? state.ReadyForDepartureTime,
            state.Phase,
            visualStatus,
            delayMinutes,
            state.Phase == FlightPhase.Departed,
            GetDepartureStatusText(state, waitingReason, delayMinutes),
            waitingReason,
            expectedWaitMinutes);
    }

    private static BoardFlightVisualStatus GetDelayVisualStatus(int delayMinutes)
    {
        return delayMinutes switch
        {
            >= 15 => BoardFlightVisualStatus.Danger,
            > 0 => BoardFlightVisualStatus.Delay,
            _ => BoardFlightVisualStatus.OnTime,
        };
    }

    private static string? GetWaitingReason(FlightRotationState state, TimeSpan? departureSlot)
    {
        if (state.Phase == FlightPhase.Landed && string.IsNullOrWhiteSpace(state.CurrentStandId))
        {
            return "게이트 대기";
        }

        if (!departureSlot.HasValue)
        {
            return "출발 슬롯 대기";
        }

        if (state.ReadyForDepartureTime > departureSlot.Value)
        {
            return "턴어라운드 대기";
        }

        return null;
    }

    private int? GetExpectedWaitMinutes(FlightRotationState state, TimeSpan? departureSlot, string? waitingReason)
    {
        if (waitingReason is null)
        {
            return null;
        }

        if (state.Phase == FlightPhase.Landed && string.IsNullOrWhiteSpace(state.CurrentStandId))
        {
            return null;
        }

        if (!departureSlot.HasValue)
        {
            return null;
        }

        return Math.Max(0, (int)Math.Ceiling((state.ReadyForDepartureTime - _clock.CurrentTime).TotalMinutes));
    }

    private static BoardFlightVisualStatus GetDepartureVisualStatus(FlightRotationState state, TimeSpan? departureSlot, int delayMinutes, string? waitingReason)
    {
        if (state.Phase == FlightPhase.Departed)
        {
            return BoardFlightVisualStatus.Done;
        }

        if (state.Phase == FlightPhase.Landed && waitingReason is not null)
        {
            return BoardFlightVisualStatus.Waiting;
        }

        if (waitingReason is not null && state.Phase == FlightPhase.ReadyForDeparture && !departureSlot.HasValue)
        {
            return BoardFlightVisualStatus.Waiting;
        }

        if (state.Phase == FlightPhase.TurnAround && delayMinutes == 0)
        {
            return BoardFlightVisualStatus.Active;
        }

        if (waitingReason is not null)
        {
            return BoardFlightVisualStatus.Waiting;
        }

        return GetDelayVisualStatus(delayMinutes);
    }

    private static string GetDepartureStatusText(FlightRotationState state, string? waitingReason, int delayMinutes)
    {
        if (state.Phase == FlightPhase.Departed)
        {
            return "출발 완료";
        }

        if (waitingReason is not null && delayMinutes > 0)
        {
            return $"{waitingReason} +{delayMinutes}m";
        }

        if (waitingReason is not null)
        {
            return waitingReason;
        }

        if (state.Phase == FlightPhase.TurnAround)
        {
            return "턴어라운드 진행";
        }

        if (delayMinutes >= 15)
        {
            return $"출발 지연 +{delayMinutes}m";
        }

        if (delayMinutes > 0)
        {
            return $"출발 지연 +{delayMinutes}m";
        }

        return state.Phase == FlightPhase.ReadyForDeparture
            ? "출발 대기"
            : "출발 예정";
    }

    private void TryInjectLateInboundDelay(FlightRotationState state)
    {
        if (state.LateInboundInjected ||
            state.Plan.LateInboundDelayMinutes <= 0 ||
            !state.Plan.LateInboundTriggerTime.HasValue ||
            _clock.CurrentTime < state.Plan.LateInboundTriggerTime.Value ||
            state.Phase != FlightPhase.Scheduled)
        {
            return;
        }

        state.LateInboundInjected = true;
        state.CurrentArrivalDelayMinutes += state.Plan.LateInboundDelayMinutes;

        EmitEvent("DelayInjected", new[]
        {
            SimEventField.FromString("flight", state.Plan.ArrivalFlightNumber),
            SimEventField.FromNumber("deltaMin", state.Plan.LateInboundDelayMinutes),
            SimEventField.FromString("reason", state.Plan.LateInboundReason),
        });

        TryEmitPredictedTurnaroundWarning(state);
    }

    private void TryEmitPredictedTurnaroundWarning(FlightRotationState state)
    {
        var departureSlot = _slotTable.GetAssignedSlot(state.Plan.DepartureFlightNumber);
        if (state.TurnaroundWarningEmitted || !departureSlot.HasValue || departureSlot.Value >= state.ReadyForDepartureTime)
        {
            return;
        }

        state.TurnaroundWarningEmitted = true;
        EmitEvent("TurnAroundWarning", new[]
        {
            SimEventField.FromString("level", "WARN"),
            SimEventField.FromString("arrivalFlight", state.Plan.ArrivalFlightNumber),
            SimEventField.FromString("departureFlight", state.Plan.DepartureFlightNumber),
            SimEventField.FromString("aircraft", state.Plan.AircraftId),
            SimEventField.FromString("slot", departureSlot.Value.ToString(@"hh\:mm")),
            SimEventField.FromString("readyAt", state.ReadyForDepartureTime.ToString(@"hh\:mm")),
            SimEventField.FromNumber("minimumTurnaroundMin", state.Plan.MinimumTurnaroundMinutes),
            SimEventField.FromNumber("penaltyMin", state.CurrentStandPenaltyMinutes),
        });
    }

    private bool TryAutoAssignStand(FlightRotationState state)
    {
        if (!string.IsNullOrWhiteSpace(state.CurrentStandId))
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(state.PreferredStandId) ||
            !_standsById.TryGetValue(state.PreferredStandId, out var plannedStand) ||
            IsStandOccupiedByAnother(state, plannedStand.StandId))
        {
            if (!state.NoGateAvailableHoldEmitted)
            {
                state.NoGateAvailableHoldEmitted = true;
                EmitEvent("TaxiHold", new[]
                {
                    SimEventField.FromString("flight", state.Plan.ArrivalFlightNumber),
                    SimEventField.FromString("aircraft", state.Plan.AircraftId),
                    SimEventField.FromString("reason", "NoGateAvailable"),
                });
            }

            return false;
        }

        ApplyStandAssignment(state, plannedStand, "Automatic");
        state.NoGateAvailableHoldEmitted = false;
        return true;
    }

    private void StartTurnaround(FlightRotationState state, TimeSpan startedAt)
    {
        if (state.TurnaroundStartedAt.HasValue)
        {
            return;
        }

        state.TurnaroundStartedAt = startedAt;
        state.Phase = FlightPhase.TurnAround;
        EmitEvent("TurnAroundStarted", BuildTurnaroundStartedFields(state));
    }

    private IEnumerable<SimEventField> BuildTurnaroundStartedFields(FlightRotationState state)
    {
        var fields = new List<SimEventField>
        {
            SimEventField.FromString("arrivalFlight", state.Plan.ArrivalFlightNumber),
            SimEventField.FromString("departureFlight", state.Plan.DepartureFlightNumber),
            SimEventField.FromString("aircraft", state.Plan.AircraftId),
            SimEventField.FromNumber("minimumTurnaroundMin", state.Plan.MinimumTurnaroundMinutes),
            SimEventField.FromNumber("penaltyMin", state.CurrentStandPenaltyMinutes),
        };

        if (!string.IsNullOrWhiteSpace(state.CurrentStandId))
        {
            fields.Add(SimEventField.FromString("stand", state.CurrentStandId));
        }

        if (state.CurrentStandType.HasValue)
        {
            fields.Add(SimEventField.FromString("standType", FormatStandType(state.CurrentStandType.Value)));
        }

        return fields;
    }

    private void ApplyStandAssignment(FlightRotationState state, StandDefinition stand, string mode)
    {
        var penaltyMinutes = GetStandPenaltyMinutes(state, stand);
        state.PreferredStandId = stand.StandId;
        state.CurrentStandId = stand.StandId;
        state.CurrentStandType = stand.Type;
        state.CurrentStandPenaltyMinutes = penaltyMinutes;
        state.StandAssignedAt = _clock.CurrentTime;
        EmitStandAssigned(state, stand, penaltyMinutes, mode);
    }

    private void ReleaseStand(FlightRotationState state, string mode)
    {
        if (string.IsNullOrWhiteSpace(state.CurrentStandId) ||
            !_standsById.TryGetValue(state.CurrentStandId, out var stand))
        {
            state.CurrentStandId = null;
            state.CurrentStandType = null;
            state.CurrentStandPenaltyMinutes = 0;
            return;
        }

        EmitStandReleased(state, stand, mode);
        state.CurrentStandId = null;
        state.CurrentStandType = null;
        state.CurrentStandPenaltyMinutes = 0;
        state.StandAssignedAt = null;
    }

    private void EmitStandAssigned(FlightRotationState state, StandDefinition stand, int penaltyMinutes, string mode)
    {
        EmitEvent("StandAssigned", new[]
        {
            SimEventField.FromString("arrivalFlight", state.Plan.ArrivalFlightNumber),
            SimEventField.FromString("departureFlight", state.Plan.DepartureFlightNumber),
            SimEventField.FromString("aircraft", state.Plan.AircraftId),
            SimEventField.FromString("stand", stand.StandId),
            SimEventField.FromString("standType", FormatStandType(stand.Type)),
            SimEventField.FromString("mode", mode),
            SimEventField.FromNumber("penaltyMin", penaltyMinutes),
        });
    }

    private void EmitStandReleased(FlightRotationState state, StandDefinition stand, string mode)
    {
        EmitEvent("StandReleased", new[]
        {
            SimEventField.FromString("arrivalFlight", state.Plan.ArrivalFlightNumber),
            SimEventField.FromString("departureFlight", state.Plan.DepartureFlightNumber),
            SimEventField.FromString("aircraft", state.Plan.AircraftId),
            SimEventField.FromString("stand", stand.StandId),
            SimEventField.FromString("standType", FormatStandType(stand.Type)),
            SimEventField.FromString("mode", mode),
            SimEventField.FromNumber("penaltyMin", state.CurrentStandPenaltyMinutes),
        });
    }

    private StandSelection? SelectPlannedStand(FlightRotationState state)
    {
        if (_scenario.Stands.Count == 0)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(state.PreferredStandId))
        {
            var preferred = _scenario.Stands.SingleOrDefault(stand => string.Equals(stand.StandId, state.PreferredStandId, StringComparison.OrdinalIgnoreCase));
            if (preferred is not null)
            {
                return new StandSelection(preferred, GetStandPenaltyMinutes(state, preferred));
            }
        }

        return _scenario.Stands
            .Select(stand => new StandSelection(stand, GetStandPenaltyMinutes(state, stand)))
            .OrderBy(selection => selection.PenaltyMinutes)
            .ThenBy(selection => GetStandPreferenceOrder(selection.Stand.Type))
            .ThenBy(selection => selection.Stand.StandId, StringComparer.OrdinalIgnoreCase)
            .First();
    }

    private bool IsStandOccupiedByAnother(FlightRotationState currentState, string standId)
    {
        return _rotationStates.Any(state =>
            !ReferenceEquals(state, currentState) &&
            !string.IsNullOrWhiteSpace(state.CurrentStandId) &&
            string.Equals(state.CurrentStandId, standId, StringComparison.OrdinalIgnoreCase) &&
            state.Phase != FlightPhase.Departed);
    }

    private int GetProjectedTurnaroundPenaltyMinutes(FlightRotationState state)
    {
        if (!HasStandModel)
        {
            return 0;
        }

        if (!string.IsNullOrWhiteSpace(state.CurrentStandId) && _standsById.TryGetValue(state.CurrentStandId, out var currentStand))
        {
            return GetStandPenaltyMinutes(state, currentStand);
        }

        if (!string.IsNullOrWhiteSpace(state.PreferredStandId) && _standsById.TryGetValue(state.PreferredStandId, out var preferredStand))
        {
            return GetStandPenaltyMinutes(state, preferredStand);
        }

        return _scenario.Stands.Count == 0
            ? 0
            : _scenario.Stands.Min(stand => GetStandPenaltyMinutes(state, stand));
    }

    private bool HasStandOccupancyStarted(FlightRotationState state)
    {
        return !string.IsNullOrWhiteSpace(state.CurrentStandId);
    }

    private TimeSpan GetPlannedStandStartTime(FlightRotationState state)
    {
        return state.ActualArrivalTime;
    }

    private TimeSpan GetDisplayedStandStartTime(FlightRotationState state)
    {
        return state.StandAssignedAt ?? GetPlannedStandStartTime(state);
    }

    private TimeSpan GetDisplayedStandEndTime(FlightRotationState state, int penaltyMinutes)
    {
        var readyAt = (state.TurnaroundStartedAt ?? state.ActualArrivalTime) + TimeSpan.FromMinutes(state.Plan.MinimumTurnaroundMinutes + penaltyMinutes);
        var departureSlot = _slotTable.GetAssignedSlot(state.Plan.DepartureFlightNumber) ?? state.Plan.DepartureSlotTime;
        if (!departureSlot.HasValue)
        {
            return readyAt;
        }

        return departureSlot.Value > readyAt ? departureSlot.Value : readyAt;
    }


    private int GetStandPenaltyMinutes(FlightRotationState state, StandDefinition stand)
    {
        if (string.IsNullOrWhiteSpace(state.Plan.AircraftTypeId) ||
            !_aircraftTypesById.TryGetValue(state.Plan.AircraftTypeId, out var aircraftType))
        {
            return 0;
        }

        if (aircraftType.SizeClass != AircraftSizeClass.Wide)
        {
            return 0;
        }

        return stand.Type switch
        {
            StandType.ContactDouble => 0,
            StandType.ContactSingle => 15,
            StandType.Remote => 10,
            _ => 0,
        };
    }

    private static int GetStandPreferenceOrder(StandType standType)
    {
        return standType switch
        {
            StandType.ContactSingle => 0,
            StandType.ContactDouble => 1,
            StandType.Remote => 2,
            _ => 99,
        };
    }

    private static string FormatStandType(StandType standType)
    {
        return standType switch
        {
            StandType.ContactSingle => "contact-single",
            StandType.ContactDouble => "contact-double",
            StandType.Remote => "remote",
            _ => throw new ArgumentOutOfRangeException(nameof(standType), standType, "알 수 없는 스탠드 타입입니다."),
        };
    }

    private sealed class ReassignmentEvaluation
    {
        public ReassignmentEvaluation(bool canApply, string? rejectionReason, IReadOnlyList<ReassignAffectedFlight> affectedFlights)
        {
            CanApply = canApply;
            RejectionReason = rejectionReason;
            AffectedFlights = affectedFlights;
        }

        public bool CanApply { get; }

        public string? RejectionReason { get; }

        public IReadOnlyList<ReassignAffectedFlight> AffectedFlights { get; }
    }

    private sealed class StandSelection
    {
        public StandSelection(StandDefinition stand, int penaltyMinutes)
        {
            Stand = stand;
            PenaltyMinutes = penaltyMinutes;
        }

        public StandDefinition Stand { get; }

        public int PenaltyMinutes { get; }
    }

}
