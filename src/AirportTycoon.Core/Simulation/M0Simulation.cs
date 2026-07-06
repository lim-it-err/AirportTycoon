using AirportTycoon.Core.Abstractions;
using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;

namespace AirportTycoon.Core.Simulation;

public sealed class M0Simulation
{
    private const int MaximumSatisfactionScore = 100;
    private const int RemoteStandPenaltyScore = 3;
    private const int DiversionAcceptanceRevenueBonus = 2_000_000;
    private const int DiversionAcceptanceReputationDelta = 3;
    private const int DiversionRejectionReputationDelta = -2;
    private const int FuelEmergencyReputationDelta = -12;
    private static readonly TimeSpan StandPlanBuffer = TimeSpan.FromMinutes(5);
    private readonly ISimClock _clock;
    private readonly IRng _rng;
    private readonly AirportScenario _scenario;
    private readonly ISimEventSink _eventSink;
    private readonly IReplayCommandSink? _replayCommandSink;
    private readonly List<FlightRotationState> _rotationStates;
    private readonly List<DiversionRequestState> _diversionStates;
    private readonly RunwaySlotTable _slotTable;
    private readonly Dictionary<string, StandDefinition> _standsById;
    private readonly Dictionary<string, AircraftTypeDefinition> _aircraftTypesById;
    private readonly Queue<BusTripTicket> _busQueue = new();
    private readonly List<ActiveBusTrip> _activeBusTrips = new();
    private readonly HashSet<string> _standOverlapForecastKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<RunwayCapacityProfile> _capacityForecastEmitted = new();
    private readonly HashSet<RunwayCapacityProfile> _capacityActiveEmitted = new();
    private readonly HashSet<RunwayClosureWindow> _closureStartedEmitted = new();
    private readonly HashSet<RunwayClosureWindow> _closureEndedEmitted = new();
    private readonly HashSet<RunwayClosureWindow> _closureWaveEmitted = new();
    private readonly HashSet<GroundStopWindow> _groundStopStartedEmitted = new();
    private readonly HashSet<GroundStopWindow> _groundStopEndedEmitted = new();
    private readonly HashSet<string> _airborneHoldingEmitted = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _departureClosureHoldEmitted = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _groundStopApplied = new(StringComparer.OrdinalIgnoreCase);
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

        _rng = rng ?? throw new ArgumentNullException(nameof(rng));
        _scenario = scenario ?? throw new ArgumentNullException(nameof(scenario));
        _eventSink = eventSink ?? throw new ArgumentNullException(nameof(eventSink));
        _replayCommandSink = replayCommandSink;
        _allowLegacyPostOccupancyStandReassign = allowLegacyPostOccupancyStandReassign;
        _slotTable = new RunwaySlotTable(scenario.RunwayId, eventSink);
        _standsById = scenario.Stands.ToDictionary(stand => stand.StandId, StringComparer.OrdinalIgnoreCase);
        _aircraftTypesById = scenario.AircraftTypes.ToDictionary(type => type.TypeId, StringComparer.OrdinalIgnoreCase);
        _rotationStates = scenario.Rotations
            .Select(plan => new FlightRotationState(plan, ResolveArrivalDelayMinutes(plan, _rng), ResolvePassengerCount(plan)))
            .OrderBy(state => state.Plan.ArrivalSlotTime)
            .ToList();
        _diversionStates = scenario.DiversionRequests
            .Select(request => new DiversionRequestState(request))
            .OrderBy(state => state.Definition.RequestTime)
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

    public IReadOnlyList<DiversionRequestSnapshot> GetDiversionRequests()
    {
        return _diversionStates
            .Select(state => new DiversionRequestSnapshot(
                state.Definition,
                state.Status,
                state.RequestEmitted,
                state.AssignedSlot))
            .ToArray();
    }

    public DiversionDecisionResult AcceptDiversion(string requestId)
    {
        _replayCommandSink?.Record(new ReplayCommand(_clock.CurrentTime, ReplayCommandType.AcceptDiversion, requestId: requestId));

        var state = FindDiversionState(requestId);
        if (!CanApplyDiversionDecision(state, out var rejectionReason))
        {
            EmitDiversionDecisionRejected(state, "Accept", rejectionReason);
            return new DiversionDecisionResult(false, rejectionReason);
        }

        var assignedSlot = FindNextDiversionArrivalSlot(Max(_clock.CurrentTime, state.Definition.RequestTime), state.Definition.FuelDeadline);
        if (!assignedSlot.HasValue)
        {
            rejectionReason = "FuelDeadlineExceeded";
            EmitDiversionDecisionRejected(state, "Accept", rejectionReason);
            return new DiversionDecisionResult(false, rejectionReason);
        }

        if (!_slotTable.TryAssign(state.Definition.ArrivalFlightNumber, assignedSlot.Value, RunwayOperationType.Arrival, _clock.CurrentTime, out rejectionReason))
        {
            EmitDiversionDecisionRejected(state, "Accept", rejectionReason ?? "SlotUnavailable");
            return new DiversionDecisionResult(false, rejectionReason);
        }

        var rotationState = CreateAcceptedDiversionRotation(state, assignedSlot.Value);
        _rotationStates.Add(rotationState);
        _rotationStates.Sort((left, right) => left.Plan.ArrivalSlotTime.CompareTo(right.Plan.ArrivalSlotTime));
        state.Status = DiversionRequestStatus.Accepted;
        state.AssignedSlot = assignedSlot.Value;

        EmitSlotAssigned(state.Definition.ArrivalFlightNumber, assignedSlot.Value, RunwayOperationType.Arrival);
        EmitEvent("DiversionAccepted", new[]
        {
            SimEventField.FromString("requestId", state.Definition.RequestId),
            SimEventField.FromString("flight", state.Definition.ArrivalFlightNumber),
            SimEventField.FromString("origin", state.Definition.Origin),
            SimEventField.FromString("aircraftType", state.Definition.AircraftTypeId),
            SimEventField.FromNumber("passengers", state.Definition.PassengerCount),
            SimEventField.FromString("slot", assignedSlot.Value.ToString(@"hh\:mm")),
            SimEventField.FromNumber("revenueBonus", DiversionAcceptanceRevenueBonus),
            SimEventField.FromNumber("reputationDelta", DiversionAcceptanceReputationDelta),
        });

        return new DiversionDecisionResult(true, null, assignedSlot.Value);
    }

    public DiversionDecisionResult RejectDiversion(string requestId)
    {
        _replayCommandSink?.Record(new ReplayCommand(_clock.CurrentTime, ReplayCommandType.RejectDiversion, requestId: requestId));

        var state = FindDiversionState(requestId);
        if (!CanApplyDiversionDecision(state, out var rejectionReason))
        {
            EmitDiversionDecisionRejected(state, "Reject", rejectionReason);
            return new DiversionDecisionResult(false, rejectionReason);
        }

        state.Status = DiversionRequestStatus.Rejected;
        EmitDiversionRejected(state, "PlayerRejected", "DiversionRejected");
        return new DiversionDecisionResult(true, null);
    }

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

    public ReassignPreview PreviewReassignDeep(string flightNumber, TimeSpan newSlotTime)
    {
        var rotationState = FindRotationState(flightNumber);
        var evaluation = EvaluateDeepReassignment(rotationState, flightNumber, newSlotTime);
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
            SimEventField.FromNumber("savedDelayMin", CalculateSavedDelayMinutes(evaluation.AffectedFlights)),
        });

        return new ReassignResult(true, null, evaluation.AffectedFlights);
    }

    public ReassignResult ReassignSlotDeep(string flightNumber, TimeSpan newSlotTime)
    {
        _replayCommandSink?.Record(new ReplayCommand(_clock.CurrentTime, ReplayCommandType.ReassignSlot, flightNumber, newSlotTime, useDeepCascade: true));

        var rotationState = FindRotationState(flightNumber);
        var evaluation = EvaluateDeepReassignment(rotationState, flightNumber, newSlotTime);
        if (!evaluation.CanApply)
        {
            EmitReassignmentRejected(flightNumber, newSlotTime, evaluation.RejectionReason ?? "재배정이 거부되었습니다.");
            return new ReassignResult(false, evaluation.RejectionReason, evaluation.AffectedFlights);
        }

        ApplyDeepEvaluation(evaluation, flightNumber);
        EmitEvent("SlotReassigned", new[]
        {
            SimEventField.FromString("flight", flightNumber),
            SimEventField.FromString("runway", _scenario.RunwayId),
            SimEventField.FromString("slot", newSlotTime.ToString(@"hh\:mm")),
            SimEventField.FromString("mode", "DeepCascade"),
            SimEventField.FromNumber("savedDelayMin", CalculateSavedDelayMinutes(evaluation.AffectedFlights)),
        });

        return new ReassignResult(true, null, evaluation.AffectedFlights);
    }

    public RecoveryQueueResult ConfirmRecoveryQueue(IEnumerable<string> departureFlightNumbers)
    {
        var orderedFlights = NormalizeFlightOrder(departureFlightNumbers);
        _replayCommandSink?.Record(new ReplayCommand(_clock.CurrentTime, ReplayCommandType.ConfirmRecoveryQueue, flightNumbers: orderedFlights));

        var evaluation = BuildRecoveryQueueEvaluation(orderedFlights);
        if (!evaluation.CanApply)
        {
            EmitRecoveryQueueRejected(evaluation.RejectionReason ?? "복구 큐 확정이 거부되었습니다.");
            return new RecoveryQueueResult(false, evaluation.RejectionReason, Array.Empty<RecoveryQueueAssignment>(), evaluation.AffectedFlights);
        }

        ApplyDeepEvaluation(evaluation, orderedFlights.ToArray());
        var assignments = orderedFlights
            .Select(flight => new RecoveryQueueAssignment(flight, evaluation.FinalSlotTimesByFlight[flight]))
            .ToArray();

        EmitEvent("RecoveryQueueConfirmed", new[]
        {
            SimEventField.FromString("flights", string.Join(",", orderedFlights)),
            SimEventField.FromNumber("assignedCount", assignments.Length),
            SimEventField.FromString("firstSlot", assignments.First().AssignedSlot.ToString(@"hh\:mm")),
            SimEventField.FromString("lastSlot", assignments.Last().AssignedSlot.ToString(@"hh\:mm")),
            SimEventField.FromNumber("affectedFlights", evaluation.AffectedFlights.Count),
        });

        return new RecoveryQueueResult(true, null, assignments, evaluation.AffectedFlights);
    }

    public ReassignPreview PreviewShiftRotation(string rotationId, int deltaMinutes)
    {
        var rotationState = FindRotationStateByRotationId(rotationId);
        var evaluation = EvaluateRotationShift(rotationState, deltaMinutes);
        return new ReassignPreview(evaluation.CanApply, evaluation.RejectionReason, evaluation.AffectedFlights);
    }

    public ReassignPreview PreviewShiftRotationDeep(string rotationId, int deltaMinutes)
    {
        var rotationState = FindRotationStateByRotationId(rotationId);
        var evaluation = EvaluateDeepRotationShift(rotationState, deltaMinutes);
        return new ReassignPreview(evaluation.CanApply, evaluation.RejectionReason, evaluation.AffectedFlights);
    }

    public ReassignResult ShiftRotation(string rotationId, int deltaMinutes)
    {
        _replayCommandSink?.Record(new ReplayCommand(_clock.CurrentTime, ReplayCommandType.ShiftRotation, rotationId: rotationId, deltaMinutes: deltaMinutes));

        var rotationState = FindRotationStateByRotationId(rotationId);
        var evaluation = EvaluateRotationShift(rotationState, deltaMinutes);
        if (!evaluation.CanApply)
        {
            EmitRotationShiftRejected(rotationState, deltaMinutes, evaluation.RejectionReason ?? "로테이션 시프트가 거부되었습니다.");
            return new ReassignResult(false, evaluation.RejectionReason, evaluation.AffectedFlights);
        }

        var delta = TimeSpan.FromMinutes(deltaMinutes);
        var newArrivalSlot = rotationState.AssignedArrivalSlotTime + delta;
        var currentDepartureSlot = _slotTable.GetAssignedSlot(rotationState.Plan.DepartureFlightNumber);
        var newDepartureSlot = currentDepartureSlot!.Value + delta;

        if (!_slotTable.TryReassignPair(
            rotationState.Plan.ArrivalFlightNumber,
            newArrivalSlot,
            rotationState.Plan.DepartureFlightNumber,
            newDepartureSlot,
            _clock.CurrentTime,
            out var rejectionReason))
        {
            EmitRotationShiftRejected(rotationState, deltaMinutes, rejectionReason ?? "로테이션 시프트가 거부되었습니다.");
            return new ReassignResult(false, rejectionReason, evaluation.AffectedFlights);
        }

        rotationState.AssignedArrivalSlotTime = newArrivalSlot;
        rotationState.TurnaroundWarningEmitted = false;
        TryEmitPredictedTurnaroundWarning(rotationState);

        EmitEvent("RotationShifted", new[]
        {
            SimEventField.FromString("rotationId", rotationState.Plan.RotationId),
            SimEventField.FromString("arrivalFlight", rotationState.Plan.ArrivalFlightNumber),
            SimEventField.FromString("departureFlight", rotationState.Plan.DepartureFlightNumber),
            SimEventField.FromNumber("deltaMinutes", deltaMinutes),
            SimEventField.FromString("arrivalSlot", newArrivalSlot.ToString(@"hh\:mm")),
            SimEventField.FromString("departureSlot", newDepartureSlot.ToString(@"hh\:mm")),
        });

        return new ReassignResult(true, null, evaluation.AffectedFlights);
    }

    public ReassignResult ShiftRotationDeep(string rotationId, int deltaMinutes)
    {
        _replayCommandSink?.Record(new ReplayCommand(_clock.CurrentTime, ReplayCommandType.ShiftRotation, rotationId: rotationId, deltaMinutes: deltaMinutes, useDeepCascade: true));

        var rotationState = FindRotationStateByRotationId(rotationId);
        var evaluation = EvaluateDeepRotationShift(rotationState, deltaMinutes);
        if (!evaluation.CanApply)
        {
            EmitRotationShiftRejected(rotationState, deltaMinutes, evaluation.RejectionReason ?? "로테이션 시프트가 거부되었습니다.");
            return new ReassignResult(false, evaluation.RejectionReason, evaluation.AffectedFlights);
        }

        ApplyDeepEvaluation(evaluation, rotationState.Plan.ArrivalFlightNumber, rotationState.Plan.DepartureFlightNumber);
        EmitEvent("RotationShifted", new[]
        {
            SimEventField.FromString("rotationId", rotationState.Plan.RotationId),
            SimEventField.FromString("arrivalFlight", rotationState.Plan.ArrivalFlightNumber),
            SimEventField.FromString("departureFlight", rotationState.Plan.DepartureFlightNumber),
            SimEventField.FromNumber("deltaMinutes", deltaMinutes),
            SimEventField.FromString("arrivalSlot", evaluation.FinalSlotTimesByFlight[rotationState.Plan.ArrivalFlightNumber].ToString(@"hh\:mm")),
            SimEventField.FromString("departureSlot", evaluation.FinalSlotTimesByFlight[rotationState.Plan.DepartureFlightNumber].ToString(@"hh\:mm")),
            SimEventField.FromString("mode", "DeepCascade"),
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
            if (WouldOverlapStandPlan(state, stand.StandId))
            {
                const string reason = "PlannedOverlap";
                EmitStandReassignRejected(flightNumber, standId, reason);
                return new StandReassignResult(false, reason, null, 0);
            }

            state.PreferredStandId = stand.StandId;
            var penaltyMinutes = GetStandPenaltyMinutes(state, stand);
            EmitStandAssigned(state, stand, penaltyMinutes, "ManualPreference");
            return new StandReassignResult(true, null, stand.StandId, penaltyMinutes, GetStandPenaltyReason(state, stand));
        }

        if (state.Phase == FlightPhase.Landed && IsStandOccupiedByAnother(state, stand.StandId))
        {
            var reason = $"이미 다른 기체가 스탠드를 점유 중입니다: {stand.StandId}";
            EmitStandAssignmentRejected(flightNumber, standId, reason);
            return new StandReassignResult(false, reason, null, 0);
        }

        if (WouldOverlapStandPlan(state, stand.StandId))
        {
            const string reason = "PlannedOverlap";
            EmitStandReassignRejected(flightNumber, standId, reason);
            return new StandReassignResult(false, reason, null, 0);
        }

        if (string.Equals(state.CurrentStandId, stand.StandId, StringComparison.OrdinalIgnoreCase))
        {
            state.PreferredStandId = stand.StandId;
            return new StandReassignResult(true, null, stand.StandId, state.CurrentStandPenaltyMinutes, GetStandPenaltyReason(state, stand));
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

        return new StandReassignResult(true, null, stand.StandId, state.CurrentStandPenaltyMinutes, GetStandPenaltyReason(state, stand));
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

        if (WouldOverlapStandPlan(state, stand.StandId))
        {
            return new StandReassignPreview(standId, false, "PlannedOverlap", 0);
        }

        return new StandReassignPreview(standId, true, null, GetStandPenaltyMinutes(state, stand), GetStandPenaltyReason(state, stand));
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
                    "게이트 대기",
                    state.PassengerCount,
                    GetCurrentOnboardWaitMinutes(state)));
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
                    HasStandOccupancyStarted(state),
                    state.PassengerCount,
                    GetTerminalPassengerCount(state),
                    state.PassengerPhase,
                    IsBusQueueWaiting(state),
                    HasStandOverlapForecast(state)));
            }
        }

        foreach (var stand in _scenario.Stands)
        {
            var occupiedState = _rotationStates.FirstOrDefault(state => string.Equals(state.CurrentStandId, stand.StandId, StringComparison.OrdinalIgnoreCase));
            if (occupiedState is null)
            {
                stands.Add(new BoardStandSnapshot(stand.StandId, stand.Type, null, null, null, null, null, null, 0.0f, 0, 0, null, false));
                continue;
            }

            var occupiedFrom = GetDisplayedStandStartTime(occupiedState);
            var occupiedUntil = _slotTable.GetAssignedSlot(occupiedState.Plan.DepartureFlightNumber) ?? GetOperationalReadyForDepartureTime(occupiedState);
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
                occupiedState.CurrentStandPenaltyMinutes,
                GetTerminalPassengerCount(occupiedState),
                occupiedState.PassengerPhase,
                IsBusQueueWaiting(occupiedState),
                HasStandOverlapForecast(occupiedState)));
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
            waitingFlights,
            BuildBusFleetSnapshot());
    }

    private static int ResolveArrivalDelayMinutes(FlightRotationPlan plan, IRng rng)
    {
        if (plan.RandomArrivalDelayMaxMinutes <= 0)
        {
            return plan.PlannedArrivalDelayMinutes;
        }

        return plan.PlannedArrivalDelayMinutes + rng.NextInt(0, plan.RandomArrivalDelayMaxMinutes + 1);
    }

    private int ResolvePassengerCount(FlightRotationPlan plan)
    {
        if (string.IsNullOrWhiteSpace(plan.AircraftTypeId) ||
            !_aircraftTypesById.TryGetValue(plan.AircraftTypeId, out var aircraftType))
        {
            return 0;
        }

        return (int)Math.Round(aircraftType.Seats * plan.LoadFactor, MidpointRounding.AwayFromZero);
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

        var plannedWindows = new Dictionary<string, List<StandPlanWindow>>(StringComparer.OrdinalIgnoreCase);
        foreach (var state in _rotationStates)
        {
            var selection = SelectPlannedStand(state, plannedWindows);
            if (selection is null)
            {
                continue;
            }

            state.PreferredStandId = selection.Stand.StandId;
            AddStandPlanWindow(plannedWindows, selection.Stand.StandId, state);
            EmitStandAssigned(state, selection.Stand, selection.PenaltyMinutes, "Planned");
        }
    }

    private void AssignSlotOrThrow(string flightNumber, TimeSpan slotTime, RunwayOperationType operationType)
    {
        if (!_slotTable.TryAssign(flightNumber, slotTime, operationType, _scenario.StartTime, out var rejectionReason))
        {
            throw new InvalidOperationException(rejectionReason);
        }

        EmitSlotAssigned(flightNumber, slotTime, operationType);
    }

    private void EmitSlotAssigned(string flightNumber, TimeSpan slotTime, RunwayOperationType operationType)
    {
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
        UpdateInboundStatuses();
        ProcessBusTrips();
        ProcessRunwayDisruptions();
        UpdateFuelStates();
        ProcessDiversionRequests();
        foreach (var state in _rotationStates)
        {
            ProcessRotation(state);
        }

        UpdateInboundStatuses();
        UpdateFuelStates();
        DispatchQueuedBusTrips();
        EmitStandOverlapForecasts();
    }

    private void UpdateInboundStatuses()
    {
        foreach (var state in _rotationStates)
        {
            var nextStatus = ResolveInboundStatus(state);
            if (state.InboundStatus == nextStatus)
            {
                continue;
            }

            state.InboundStatus = nextStatus;
            EmitEvent("InboundStatusChanged", new[]
            {
                SimEventField.FromString("flight", state.Plan.ArrivalFlightNumber),
                SimEventField.FromString("aircraft", state.Plan.AircraftId),
                SimEventField.FromString("status", FormatInboundStatus(nextStatus)),
                SimEventField.FromString("eta", state.ActualArrivalTime.ToString(@"hh\:mm")),
                SimEventField.FromNumber("delayMin", state.CurrentArrivalDelayMinutes),
            });
        }
    }

    private void UpdateFuelStates()
    {
        foreach (var state in _rotationStates.Where(state => state.Phase == FlightPhase.Scheduled))
        {
            var holdingMinutes = GetCurrentHoldingDelayMinutes(state);
            var remainingMinutes = state.Plan.HoldingBudgetMinutes - holdingMinutes;
            if (holdingMinutes > state.Plan.HoldingBudgetMinutes)
            {
                if (state.FuelEmergencyDeclared)
                {
                    continue;
                }

                state.FuelEmergencyDeclared = true;
                EmitEvent("FuelEmergencyDeclared", new[]
                {
                    SimEventField.FromString("level", "ERROR"),
                    SimEventField.FromString("flight", state.Plan.ArrivalFlightNumber),
                    SimEventField.FromString("aircraft", state.Plan.AircraftId),
                    SimEventField.FromNumber("holdingMin", holdingMinutes),
                    SimEventField.FromNumber("budgetMin", state.Plan.HoldingBudgetMinutes),
                    SimEventField.FromNumber("remainingMin", remainingMinutes),
                    SimEventField.FromNumber("reputationDelta", FuelEmergencyReputationDelta),
                    SimEventField.FromString("forcedSlot", state.AssignedArrivalSlotTime.ToString(@"hh\:mm")),
                });
                continue;
            }

            if (!state.FuelWarningEmitted && IsFuelLow(holdingMinutes, state.Plan.HoldingBudgetMinutes))
            {
                state.FuelWarningEmitted = true;
                EmitEvent("FuelEmergencyWarning", new[]
                {
                    SimEventField.FromString("level", "WARN"),
                    SimEventField.FromString("flight", state.Plan.ArrivalFlightNumber),
                    SimEventField.FromString("aircraft", state.Plan.AircraftId),
                    SimEventField.FromNumber("holdingMin", holdingMinutes),
                    SimEventField.FromNumber("budgetMin", state.Plan.HoldingBudgetMinutes),
                    SimEventField.FromNumber("remainingMin", remainingMinutes),
                });
            }
        }
    }

    private InboundFlightStatus ResolveInboundStatus(FlightRotationState state)
    {
        if (state.Phase == FlightPhase.Diverted)
        {
            return InboundFlightStatus.Cancelled;
        }

        if (state.Phase != FlightPhase.Scheduled)
        {
            return InboundFlightStatus.Landed;
        }

        var previousState = FindPreviousAircraftRotation(state);
        return previousState is null || previousState.Phase == FlightPhase.Departed
            ? InboundFlightStatus.EnRoute
            : InboundFlightStatus.Scheduled;
    }

    private FlightRotationState? FindPreviousAircraftRotation(FlightRotationState currentState)
    {
        return _rotationStates
            .Where(state =>
                !ReferenceEquals(state, currentState) &&
                string.Equals(state.Plan.AircraftId, currentState.Plan.AircraftId, StringComparison.OrdinalIgnoreCase) &&
                state.Plan.ArrivalSlotTime < currentState.Plan.ArrivalSlotTime)
            .OrderByDescending(state => state.Plan.ArrivalSlotTime)
            .ThenByDescending(state => state.Plan.RotationId, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }

    private void ProcessDiversionRequests()
    {
        foreach (var state in _diversionStates)
        {
            if (!state.RequestEmitted && _clock.CurrentTime >= state.Definition.RequestTime)
            {
                state.RequestEmitted = true;
                EmitEvent("DiversionRequested", new[]
                {
                    SimEventField.FromString("requestId", state.Definition.RequestId),
                    SimEventField.FromString("origin", state.Definition.Origin),
                    SimEventField.FromString("aircraftType", state.Definition.AircraftTypeId),
                    SimEventField.FromString("flight", state.Definition.ArrivalFlightNumber),
                    SimEventField.FromNumber("passengers", state.Definition.PassengerCount),
                    SimEventField.FromString("fuelDeadline", state.Definition.FuelDeadline.ToString(@"hh\:mm")),
                });
            }

            if (state.RequestEmitted &&
                state.Status == DiversionRequestStatus.Pending &&
                _clock.CurrentTime >= state.Definition.FuelDeadline)
            {
                state.Status = DiversionRequestStatus.TimedOut;
                EmitDiversionRejected(state, "FuelDeadlineExpired", "DiversionAutoRejected");
            }
        }
    }

    private DiversionRequestState FindDiversionState(string requestId)
    {
        if (string.IsNullOrWhiteSpace(requestId))
        {
            throw new ArgumentException("다이버전 requestId 는 비어 있을 수 없습니다.", nameof(requestId));
        }

        var state = _diversionStates.SingleOrDefault(item =>
            string.Equals(item.Definition.RequestId, requestId, StringComparison.OrdinalIgnoreCase));
        if (state is null)
        {
            throw new InvalidOperationException($"알 수 없는 다이버전 요청입니다: {requestId}");
        }

        return state;
    }

    private bool CanApplyDiversionDecision(DiversionRequestState state, out string rejectionReason)
    {
        if (!state.RequestEmitted || _clock.CurrentTime < state.Definition.RequestTime)
        {
            rejectionReason = "RequestNotOpened";
            return false;
        }

        if (state.Status != DiversionRequestStatus.Pending)
        {
            rejectionReason = $"Already{state.Status}";
            return false;
        }

        if (_clock.CurrentTime >= state.Definition.FuelDeadline)
        {
            state.Status = DiversionRequestStatus.TimedOut;
            EmitDiversionRejected(state, "FuelDeadlineExpired", "DiversionAutoRejected");
            rejectionReason = "FuelDeadlineExpired";
            return false;
        }

        rejectionReason = string.Empty;
        return true;
    }

    private TimeSpan? FindNextDiversionArrivalSlot(TimeSpan earliestTime, TimeSpan fuelDeadline)
    {
        var occupiedSlots = _slotTable.GetAllAssignments()
            .Select(assignment => assignment.SlotTime)
            .ToHashSet();

        for (var slot = RoundUpToSlot(earliestTime); slot < fuelDeadline; slot += TimeSpan.FromMinutes(5))
        {
            if (!occupiedSlots.Contains(slot) && !IsRunwayClosedAt(slot))
            {
                return slot;
            }
        }

        return null;
    }

    private FlightRotationState CreateAcceptedDiversionRotation(DiversionRequestState state, TimeSpan assignedSlot)
    {
        var definition = state.Definition;
        var plan = new FlightRotationPlan(
            "DIV-" + definition.RequestId,
            definition.AircraftId,
            definition.ArrivalFlightNumber,
            definition.ArrivalFlightNumber + "D",
            assignedSlot,
            null,
            ResolveDiversionTurnaroundMinutes(definition),
            aircraftTypeId: definition.AircraftTypeId);
        return new FlightRotationState(plan, 0, definition.PassengerCount);
    }

    private int ResolveDiversionTurnaroundMinutes(DiversionRequestDefinition definition)
    {
        return _aircraftTypesById.TryGetValue(definition.AircraftTypeId, out var aircraftType)
            ? aircraftType.BaseTurnaroundMinutes
            : 35;
    }

    private void EmitDiversionRejected(DiversionRequestState state, string reason, string eventType)
    {
        EmitEvent(eventType, new[]
        {
            SimEventField.FromString("requestId", state.Definition.RequestId),
            SimEventField.FromString("flight", state.Definition.ArrivalFlightNumber),
            SimEventField.FromString("origin", state.Definition.Origin),
            SimEventField.FromString("reason", reason),
            SimEventField.FromNumber("reputationDelta", DiversionRejectionReputationDelta),
        });
    }

    private void EmitDiversionDecisionRejected(DiversionRequestState state, string decision, string reason)
    {
        EmitEvent("DiversionDecisionRejected", new[]
        {
            SimEventField.FromString("level", "WARN"),
            SimEventField.FromString("requestId", state.Definition.RequestId),
            SimEventField.FromString("decision", decision),
            SimEventField.FromString("reason", reason),
        });
    }

    private void ProcessRotation(FlightRotationState state)
    {
        var keepProcessing = true;
        while (keepProcessing)
        {
            keepProcessing = false;
            TryInjectLateInboundDelay(state);
            ProcessPassengerPhaseTransitions(state);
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
                        EnterPassengerPhase(state, PassengerPhase.OnboardArrival);

                        if (!HasStandModel || TryAutoAssignStand(state))
                        {
                            StartTurnaround(state, state.ActualArrivalTime);
                            keepProcessing = true;
                        }
                        else
                        {
                            EnsureOnboardWaitTracking(state, state.ActualArrivalTime);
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
                    else
                    {
                        EnsureOnboardWaitTracking(state, state.ActualArrivalTime);
                    }

                    break;

                case FlightPhase.TurnAround:
                    if (!state.TurnaroundWarningEmitted &&
                        departureSlot.HasValue &&
                        departureSlot.Value < GetOperationalReadyForDepartureTime(state))
                    {
                        state.TurnaroundWarningEmitted = true;
                        EmitEvent("TurnAroundWarning", new[]
                        {
                            SimEventField.FromString("level", "WARN"),
                            SimEventField.FromString("arrivalFlight", state.Plan.ArrivalFlightNumber),
                            SimEventField.FromString("departureFlight", state.Plan.DepartureFlightNumber),
                            SimEventField.FromString("aircraft", state.Plan.AircraftId),
                            SimEventField.FromString("slot", departureSlot.Value.ToString(@"hh\:mm")),
                            SimEventField.FromString("readyAt", GetOperationalReadyForDepartureTime(state).ToString(@"hh\:mm")),
                            SimEventField.FromNumber("minimumTurnaroundMin", state.Plan.MinimumTurnaroundMinutes),
                            SimEventField.FromNumber("penaltyMin", state.CurrentStandPenaltyMinutes),
                        });
                    }

                    if (_clock.CurrentTime >= GetOperationalReadyForDepartureTime(state))
                    {
                        state.Phase = FlightPhase.ReadyForDeparture;
                        EmitEvent("ReadyForDeparture", new[]
                        {
                            SimEventField.FromString("flight", state.Plan.DepartureFlightNumber),
                            SimEventField.FromString("aircraft", state.Plan.AircraftId),
                            SimEventField.FromString("readyAt", GetOperationalReadyForDepartureTime(state).ToString(@"hh\:mm")),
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

                    if (IsRunwayClosedAt(_clock.CurrentTime))
                    {
                        EmitDepartureClosureHold(state);
                        return;
                    }

                    if (_clock.CurrentTime >= departureSlot.Value)
                    {
                        var departureDelayMinutes = CalculateDepartureDelayMinutes(GetOperationalReadyForDepartureTime(state), departureSlot);
                        EnterPassengerPhase(state, PassengerPhase.Departed);
                        EmitSatisfactionChanged(state);
                        state.Phase = FlightPhase.Departed;
                        EmitEvent("AircraftDeparted", new[]
                        {
                            SimEventField.FromString("flight", state.Plan.DepartureFlightNumber),
                            SimEventField.FromString("aircraft", state.Plan.AircraftId),
                            SimEventField.FromString("aircraftType", state.Plan.AircraftTypeId ?? string.Empty),
                            SimEventField.FromString("sizeClass", GetAircraftSizeClass(state)),
                            SimEventField.FromString("runway", _scenario.RunwayId),
                            SimEventField.FromString("slot", departureSlot.Value.ToString(@"hh\:mm")),
                        });

                        ReleaseStand(state, "Departure");
                        TryApplyRecoveryFlightTime(state, departureSlot.Value, departureDelayMinutes);
                    }

                    break;

                case FlightPhase.Diverted:
                    break;
            }
        }
    }

    private void ProcessBusTrips()
    {
        if (!HasBusFleetModel)
        {
            return;
        }

        var completedTrips = _activeBusTrips
            .Where(trip => trip.ReturnAt <= _clock.CurrentTime)
            .ToArray();

        foreach (var trip in completedTrips)
        {
            _activeBusTrips.Remove(trip);
            CompleteBusTrip(trip);
        }
    }

    private void ProcessRunwayDisruptions()
    {
        ProcessCapacityProfiles();
        ProcessRunwayClosures();
        ProcessGroundStops();
    }

    private void ProcessCapacityProfiles()
    {
        foreach (var profile in _scenario.RunwayCapacityProfiles)
        {
            var forecastTime = profile.StartTime - TimeSpan.FromMinutes(profile.ForecastLeadMinutes);
            if (_clock.CurrentTime >= forecastTime && _clock.CurrentTime < profile.StartTime && _capacityForecastEmitted.Add(profile))
            {
                EmitEvent("CapacityForecast", new[]
                {
                    SimEventField.FromString("level", "WARN"),
                    SimEventField.FromString("runway", _scenario.RunwayId),
                    SimEventField.FromString("start", profile.StartTime.ToString(@"hh\:mm")),
                    SimEventField.FromString("end", profile.EndTime.ToString(@"hh\:mm")),
                    SimEventField.FromNumber("capacityPerHour", profile.CapacityPerHour),
                    SimEventField.FromString("reason", profile.Reason),
                    SimEventField.FromNumber("predictedDemand", CountAssignedSlots(profile.StartTime, profile.EndTime)),
                });
            }

            if (_clock.CurrentTime >= profile.StartTime && _clock.CurrentTime < profile.EndTime && _capacityActiveEmitted.Add(profile))
            {
                EmitEvent("RunwayCapacityChanged", new[]
                {
                    SimEventField.FromString("runway", _scenario.RunwayId),
                    SimEventField.FromString("start", profile.StartTime.ToString(@"hh\:mm")),
                    SimEventField.FromString("end", profile.EndTime.ToString(@"hh\:mm")),
                    SimEventField.FromNumber("capacityPerHour", profile.CapacityPerHour),
                    SimEventField.FromString("reason", profile.Reason),
                });
            }
        }
    }

    private void ProcessRunwayClosures()
    {
        foreach (var closure in _scenario.RunwayClosures)
        {
            if (_clock.CurrentTime >= closure.StartTime && _clock.CurrentTime < closure.EndTime && _closureStartedEmitted.Add(closure))
            {
                EmitEvent("RunwayClosed", new[]
                {
                    SimEventField.FromString("runway", _scenario.RunwayId),
                    SimEventField.FromString("start", closure.StartTime.ToString(@"hh\:mm")),
                    SimEventField.FromString("end", closure.EndTime.ToString(@"hh\:mm")),
                    SimEventField.FromString("reason", closure.Reason),
                });
            }

            if (_clock.CurrentTime >= closure.StartTime && _clock.CurrentTime < closure.EndTime)
            {
                ApplyRunwayClosure(closure);
            }

            if (_clock.CurrentTime >= closure.EndTime)
            {
                if (_closureEndedEmitted.Add(closure))
                {
                    EmitEvent("RunwayReopened", new[]
                    {
                        SimEventField.FromString("runway", _scenario.RunwayId),
                        SimEventField.FromString("closedFrom", closure.StartTime.ToString(@"hh\:mm")),
                        SimEventField.FromString("closedUntil", closure.EndTime.ToString(@"hh\:mm")),
                        SimEventField.FromString("reason", closure.Reason),
                    });
                }

                if (_closureWaveEmitted.Add(closure))
                {
                    EmitRecoveryWave(closure);
                }
            }
        }
    }

    private void ProcessGroundStops()
    {
        foreach (var groundStop in _scenario.GroundStops)
        {
            if (_clock.CurrentTime >= groundStop.StartTime && _clock.CurrentTime < groundStop.EndTime && _groundStopStartedEmitted.Add(groundStop))
            {
                EmitEvent("GroundStop", new[]
                {
                    SimEventField.FromString("origin", groundStop.Origin),
                    SimEventField.FromString("start", groundStop.StartTime.ToString(@"hh\:mm")),
                    SimEventField.FromString("end", groundStop.EndTime.ToString(@"hh\:mm")),
                    SimEventField.FromNumber("delayMin", groundStop.DelayMinutes),
                    SimEventField.FromString("reason", groundStop.Reason),
                });
            }

            if (_clock.CurrentTime >= groundStop.StartTime && _clock.CurrentTime < groundStop.EndTime)
            {
                ApplyGroundStop(groundStop);
            }

            if (_clock.CurrentTime >= groundStop.EndTime && _groundStopEndedEmitted.Add(groundStop))
            {
                EmitEvent("GroundStopReleased", new[]
                {
                    SimEventField.FromString("origin", groundStop.Origin),
                    SimEventField.FromString("endedAt", groundStop.EndTime.ToString(@"hh\:mm")),
                    SimEventField.FromString("reason", groundStop.Reason),
                });
            }
        }
    }

    private void ApplyRunwayClosure(RunwayClosureWindow closure)
    {
        foreach (var state in _rotationStates.Where(state => state.Phase == FlightPhase.Scheduled))
        {
            if (state.ActualArrivalTime < closure.StartTime || state.ActualArrivalTime > closure.EndTime)
            {
                continue;
            }

            var holdingMinutes = Math.Max(0, (int)Math.Ceiling((closure.EndTime - state.ActualArrivalTime).TotalMinutes));
            if (holdingMinutes >= closure.DiversionAfterMinutes)
            {
                state.Phase = FlightPhase.Diverted;
                EmitEvent("DivertedAway", new[]
                {
                    SimEventField.FromString("flight", state.Plan.ArrivalFlightNumber),
                    SimEventField.FromString("aircraft", state.Plan.AircraftId),
                    SimEventField.FromString("reason", closure.Reason),
                    SimEventField.FromNumber("holdingMin", holdingMinutes),
                    SimEventField.FromNumber("loss", Math.Max(1, state.PassengerCount) * 100),
                });
                continue;
            }

            var newDelay = Math.Max(state.CurrentArrivalDelayMinutes, (int)Math.Ceiling((closure.EndTime + TimeSpan.FromMinutes(5) - state.AssignedArrivalSlotTime).TotalMinutes));
            if (newDelay <= state.CurrentArrivalDelayMinutes)
            {
                continue;
            }

            state.CurrentArrivalDelayMinutes = newDelay;
            var holdKey = $"{closure.StartTime:hh\\:mm}-{closure.EndTime:hh\\:mm}:{state.Plan.ArrivalFlightNumber}";
            if (_airborneHoldingEmitted.Add(holdKey))
            {
                EmitEvent("AirborneHolding", new[]
                {
                    SimEventField.FromString("flight", state.Plan.ArrivalFlightNumber),
                    SimEventField.FromString("aircraft", state.Plan.AircraftId),
                    SimEventField.FromString("reason", "RunwayClosed"),
                    SimEventField.FromString("until", (closure.EndTime + TimeSpan.FromMinutes(5)).ToString(@"hh\:mm")),
                    SimEventField.FromNumber("delayMin", state.CurrentArrivalDelayMinutes),
                });
            }
        }
    }

    private void ApplyGroundStop(GroundStopWindow groundStop)
    {
        foreach (var state in _rotationStates.Where(state => state.Phase == FlightPhase.Scheduled && state.ActualArrivalTime >= groundStop.StartTime))
        {
            var flightPrefix = ExtractFlightPrefix(state.Plan.ArrivalFlightNumber);
            if (!string.Equals(flightPrefix, groundStop.Origin, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var key = $"{groundStop.StartTime:hh\\:mm}-{groundStop.EndTime:hh\\:mm}:{state.Plan.ArrivalFlightNumber}";
            if (!_groundStopApplied.Add(key))
            {
                continue;
            }

            state.CurrentArrivalDelayMinutes += groundStop.DelayMinutes;
            EmitEvent("GroundStopDelayApplied", new[]
            {
                SimEventField.FromString("flight", state.Plan.ArrivalFlightNumber),
                SimEventField.FromString("origin", groundStop.Origin),
                SimEventField.FromNumber("delayMin", groundStop.DelayMinutes),
                SimEventField.FromString("reason", groundStop.Reason),
                SimEventField.FromString("newEta", state.ActualArrivalTime.ToString(@"hh\:mm")),
            });
        }
    }

    private void EmitDepartureClosureHold(FlightRotationState state)
    {
        if (!_departureClosureHoldEmitted.Add(state.Plan.DepartureFlightNumber))
        {
            return;
        }

        EmitEvent("TaxiHold", new[]
        {
            SimEventField.FromString("flight", state.Plan.DepartureFlightNumber),
            SimEventField.FromString("aircraft", state.Plan.AircraftId),
            SimEventField.FromString("reason", "RunwayClosed"),
        });
    }

    private void EmitRecoveryWave(RunwayClosureWindow closure)
    {
        var affected = _rotationStates
            .SelectMany(state => new[]
            {
                new { Flight = state.Plan.ArrivalFlightNumber, Slot = state.AssignedArrivalSlotTime, IsAffected = state.Phase != FlightPhase.Diverted && state.ActualArrivalTime >= closure.EndTime && state.CurrentArrivalDelayMinutes > 0 },
                new { Flight = state.Plan.DepartureFlightNumber, Slot = _slotTable.GetAssignedSlot(state.Plan.DepartureFlightNumber) ?? state.Plan.DepartureSlotTime ?? state.AssignedArrivalSlotTime, IsAffected = state.Phase != FlightPhase.Departed && state.Phase != FlightPhase.Diverted && (_slotTable.GetAssignedSlot(state.Plan.DepartureFlightNumber) ?? state.Plan.DepartureSlotTime ?? TimeSpan.MaxValue) <= closure.EndTime },
            })
            .Where(item => item.IsAffected)
            .OrderBy(item => item.Slot)
            .ToArray();
        if (affected.Length == 0)
        {
            return;
        }

        EmitEvent("RecoveryWave", new[]
        {
            SimEventField.FromString("runway", _scenario.RunwayId),
            SimEventField.FromNumber("affectedFlights", affected.Length),
            SimEventField.FromString("firstFlight", affected[0].Flight),
            SimEventField.FromString("reason", closure.Reason),
        });
    }

    private void DispatchQueuedBusTrips()
    {
        if (!HasBusFleetModel || _scenario.BusFleet is null)
        {
            return;
        }

        var dispatchedAny = false;
        while (_activeBusTrips.Count < _scenario.BusFleet.Count && _busQueue.Count > 0)
        {
            var ticket = _busQueue.Dequeue();
            var returnAt = _clock.CurrentTime + TimeSpan.FromMinutes(_scenario.BusFleet.RoundTripMinutes);
            _activeBusTrips.Add(new ActiveBusTrip(ticket, returnAt));
            dispatchedAny = true;
            EmitEvent("BusDispatched", new[]
            {
                SimEventField.FromString("flight", ticket.FlightNumber),
                SimEventField.FromString("rotationId", ticket.RotationId),
                SimEventField.FromString("stand", ticket.StandId),
                SimEventField.FromString("phase", FormatBusServiceStage(ticket.Stage)),
                SimEventField.FromNumber("tripIndex", ticket.TripIndex),
                SimEventField.FromNumber("activeBuses", _activeBusTrips.Count),
                SimEventField.FromNumber("queuedTrips", _busQueue.Count),
            });
        }

        if (dispatchedAny)
        {
            EmitBusQueueChanged();
        }
    }

    private void CompleteBusTrip(ActiveBusTrip trip)
    {
        var state = _rotationStates.First(rotation => string.Equals(rotation.Plan.RotationId, trip.Ticket.RotationId, StringComparison.OrdinalIgnoreCase));
        if (trip.Ticket.Stage == BusServiceStage.Deplaning)
        {
            state.CompletedDeplaningBusTrips++;
            if (state.CompletedDeplaningBusTrips >= state.RequiredDeplaningBusTrips)
            {
                state.DeplaningBusCompletedAt = _clock.CurrentTime;
            }
        }
        else
        {
            state.CompletedBoardingBusTrips++;
            if (state.CompletedBoardingBusTrips >= state.RequiredBoardingBusTrips)
            {
                state.BoardingBusCompletedAt = _clock.CurrentTime;
            }
        }

        EmitEvent("BusReturned", new[]
        {
            SimEventField.FromString("flight", trip.Ticket.FlightNumber),
            SimEventField.FromString("rotationId", trip.Ticket.RotationId),
            SimEventField.FromString("stand", trip.Ticket.StandId),
            SimEventField.FromString("phase", FormatBusServiceStage(trip.Ticket.Stage)),
            SimEventField.FromNumber("tripIndex", trip.Ticket.TripIndex),
            SimEventField.FromNumber("activeBuses", _activeBusTrips.Count),
            SimEventField.FromNumber("queuedTrips", _busQueue.Count),
        });

        EmitBusQueueChanged();
        DispatchQueuedBusTrips();
    }

    private void EmitBusQueueChanged()
    {
        if (!HasBusFleetModel || _scenario.BusFleet is null)
        {
            return;
        }

        EmitEvent("BusQueueChanged", new[]
        {
            SimEventField.FromNumber("fleetCount", _scenario.BusFleet.Count),
            SimEventField.FromNumber("activeBuses", _activeBusTrips.Count),
            SimEventField.FromNumber("queuedTrips", _busQueue.Count),
            SimEventField.FromNumber("availableBuses", _scenario.BusFleet.Count - _activeBusTrips.Count),
        });
    }

    private bool HasStandModel => _standsById.Count > 0;

    private bool HasBusFleetModel => _scenario.BusFleet is not null;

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
        EmitPendingSatisfactionEvents();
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

    private void EmitRotationShiftRejected(FlightRotationState state, int deltaMinutes, string rejectionReason)
    {
        EmitEvent("RotationShiftRejected", new[]
        {
            SimEventField.FromString("level", "ERROR"),
            SimEventField.FromString("rotationId", state.Plan.RotationId),
            SimEventField.FromString("arrivalFlight", state.Plan.ArrivalFlightNumber),
            SimEventField.FromString("departureFlight", state.Plan.DepartureFlightNumber),
            SimEventField.FromNumber("deltaMinutes", deltaMinutes),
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

    private void EmitRecoveryQueueRejected(string rejectionReason)
    {
        EmitEvent("RecoveryQueueRejected", new[]
        {
            SimEventField.FromString("level", "ERROR"),
            SimEventField.FromString("reason", rejectionReason),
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

    private FlightRotationState FindRotationStateByRotationId(string rotationId)
    {
        var rotationState = _rotationStates.SingleOrDefault(state =>
            string.Equals(state.Plan.RotationId, rotationId, StringComparison.OrdinalIgnoreCase));

        if (rotationState is null)
        {
            throw new InvalidOperationException($"알 수 없는 로테이션입니다: {rotationId}");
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
        if (HasFuelExceeded(affectedFlights))
        {
            return new ReassignmentEvaluation(false, "연료 부족", affectedFlights);
        }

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
            var arrivalLowerBound = GetArrivalReassignLowerBound(state);
            if (newSlotTime < arrivalLowerBound)
            {
                return new ReassignmentEvaluation(false, "도착 슬롯은 현재 시각 또는 실제 ETA보다 앞당길 수 없습니다.", affectedFlights);
            }

            var projectedReady = newSlotTime + TimeSpan.FromMinutes(state.CurrentArrivalDelayMinutes + GetProjectedTurnaroundPenaltyMinutes(state) + state.Plan.MinimumTurnaroundMinutes);
            var departureSlot = _slotTable.GetAssignedSlot(state.Plan.DepartureFlightNumber);
            if (departureSlot.HasValue && departureSlot.Value < projectedReady)
            {
                return new ReassignmentEvaluation(false, "기체 연결 턴어라운드 최소 시간 위반입니다.", affectedFlights);
            }
        }
        else if (newSlotTime < GetOperationalReadyForDepartureTime(state))
        {
            return new ReassignmentEvaluation(false, "기체 연결 턴어라운드 최소 시간 위반입니다.", affectedFlights);
        }

        return new ReassignmentEvaluation(true, null, affectedFlights);
    }

    private ReassignmentEvaluation EvaluateRotationShift(FlightRotationState state, int deltaMinutes)
    {
        var affectedFlights = BuildShiftAffectedFlights(state, deltaMinutes);
        if (HasFuelExceeded(affectedFlights))
        {
            return new ReassignmentEvaluation(false, "연료 부족", affectedFlights);
        }

        if (deltaMinutes % 5 != 0)
        {
            return new ReassignmentEvaluation(false, "로테이션 시프트는 5분 단위여야 합니다.", affectedFlights);
        }

        if (HasStandOccupancyStarted(state))
        {
            return new ReassignmentEvaluation(false, "이미 점유가 시작된 로테이션은 시프트할 수 없습니다.", affectedFlights);
        }

        if (state.Phase != FlightPhase.Scheduled)
        {
            return new ReassignmentEvaluation(false, "이미 착륙한 로테이션은 시프트할 수 없습니다.", affectedFlights);
        }

        var currentDepartureSlot = _slotTable.GetAssignedSlot(state.Plan.DepartureFlightNumber);
        if (!currentDepartureSlot.HasValue)
        {
            return new ReassignmentEvaluation(false, "출발 슬롯이 없는 로테이션은 시프트할 수 없습니다.", affectedFlights);
        }

        var delta = TimeSpan.FromMinutes(deltaMinutes);
        var newArrivalSlot = state.AssignedArrivalSlotTime + delta;
        var newDepartureSlot = currentDepartureSlot.Value + delta;
        if (newArrivalSlot < TimeSpan.Zero || newDepartureSlot < TimeSpan.Zero)
        {
            return new ReassignmentEvaluation(false, "시나리오 시작 전 슬롯으로는 시프트할 수 없습니다.", affectedFlights);
        }

        if (newArrivalSlot > _scenario.EndTime || newDepartureSlot > _scenario.EndTime)
        {
            return new ReassignmentEvaluation(false, "커퓨 또는 시나리오 종료 시각 이후 슬롯입니다.", affectedFlights);
        }

        var arrivalLowerBound = GetArrivalReassignLowerBound(state);
        if (newArrivalSlot < arrivalLowerBound)
        {
            return new ReassignmentEvaluation(false, "도착 슬롯은 현재 시각 또는 실제 ETA보다 앞당길 수 없습니다.", affectedFlights);
        }

        if (!_slotTable.CanReassignPair(
            state.Plan.ArrivalFlightNumber,
            newArrivalSlot,
            state.Plan.DepartureFlightNumber,
            newDepartureSlot,
            out var rejectionReason))
        {
            return new ReassignmentEvaluation(false, rejectionReason, affectedFlights);
        }

        if (WouldOverlapShiftedStandPlan(state, newArrivalSlot, newDepartureSlot))
        {
            return new ReassignmentEvaluation(false, "PlannedOverlap", affectedFlights);
        }

        return new ReassignmentEvaluation(true, null, affectedFlights);
    }

    private IReadOnlyList<ReassignAffectedFlight> BuildAffectedFlights(FlightRotationState state, string flightNumber, TimeSpan newSlotTime)
    {
        var currentArrivalDelay = state.CurrentArrivalDelayMinutes;
        var currentDepartureSlot = _slotTable.GetAssignedSlot(state.Plan.DepartureFlightNumber);
        var currentDepartureDelay = CalculateDepartureDelayMinutes(GetOperationalReadyForDepartureTime(state), currentDepartureSlot);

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

        var previewArrivalDelay = Math.Max(0, (int)Math.Ceiling((previewArrivalSlot + TimeSpan.FromMinutes(state.CurrentArrivalDelayMinutes) - state.Plan.ArrivalSlotTime).TotalMinutes));
        var previewReady = previewArrivalSlot + TimeSpan.FromMinutes(state.CurrentArrivalDelayMinutes + state.Plan.MinimumTurnaroundMinutes + projectedPenaltyMinutes);
        var previewDepartureDelay = CalculateDepartureDelayMinutes(previewReady, previewDepartureSlot);

        return new[]
        {
            new ReassignAffectedFlight(
                state.Plan.ArrivalFlightNumber,
                previewArrivalDelay - currentArrivalDelay,
                previewArrivalDelay,
                holdingDelayMinutes: previewArrivalDelay,
                holdingBudgetMinutes: state.Plan.HoldingBudgetMinutes),
            new ReassignAffectedFlight(
                state.Plan.DepartureFlightNumber,
                previewDepartureDelay - currentDepartureDelay,
                previewDepartureDelay),
        };
    }

    private IReadOnlyList<ReassignAffectedFlight> BuildShiftAffectedFlights(FlightRotationState state, int deltaMinutes)
    {
        var currentDepartureSlot = _slotTable.GetAssignedSlot(state.Plan.DepartureFlightNumber);
        var currentDepartureDelay = CalculateDepartureDelayMinutes(GetOperationalReadyForDepartureTime(state), currentDepartureSlot);
        var delta = TimeSpan.FromMinutes(deltaMinutes);
        var previewArrivalSlot = state.AssignedArrivalSlotTime + delta;
        var previewDepartureSlot = currentDepartureSlot.HasValue ? currentDepartureSlot.Value + delta : (TimeSpan?)null;
        var previewArrivalDelay = Math.Max(0, (int)Math.Ceiling((previewArrivalSlot + TimeSpan.FromMinutes(state.CurrentArrivalDelayMinutes) - state.Plan.ArrivalSlotTime).TotalMinutes));
        var previewReady = previewArrivalSlot + TimeSpan.FromMinutes(state.CurrentArrivalDelayMinutes + state.Plan.MinimumTurnaroundMinutes + GetProjectedTurnaroundPenaltyMinutes(state));
        var previewDepartureDelay = CalculateDepartureDelayMinutes(previewReady, previewDepartureSlot);

        return new[]
        {
            new ReassignAffectedFlight(
                state.Plan.ArrivalFlightNumber,
                previewArrivalDelay - state.CurrentArrivalDelayMinutes,
                previewArrivalDelay,
                holdingDelayMinutes: previewArrivalDelay,
                holdingBudgetMinutes: state.Plan.HoldingBudgetMinutes),
            new ReassignAffectedFlight(
                state.Plan.DepartureFlightNumber,
                deltaMinutes + previewDepartureDelay - currentDepartureDelay,
                previewDepartureDelay),
        };
    }

    private DeepReassignmentEvaluation EvaluateDeepReassignment(FlightRotationState state, string flightNumber, TimeSpan newSlotTime)
    {
        var evaluation = BuildDeepEvaluation(new[] { new SlotMove(flightNumber, newSlotTime) }, new[] { flightNumber });
        if (!evaluation.CanApply)
        {
            return evaluation;
        }

        if (IsArrivalFlight(state, flightNumber))
        {
            var arrivalLowerBound = GetArrivalReassignLowerBound(state);
            if (newSlotTime < arrivalLowerBound)
            {
                return evaluation.WithRejection("도착 슬롯은 현재 시각 또는 실제 ETA보다 앞당길 수 없습니다.");
            }
        }
        else if (newSlotTime < GetOperationalReadyForDepartureTime(state))
        {
            return evaluation.WithRejection("기체 연결 턴어라운드 최소 시간 위반입니다.");
        }

        return evaluation;
    }

    private DeepReassignmentEvaluation BuildRecoveryQueueEvaluation(IReadOnlyList<string> orderedDepartureFlights)
    {
        if (orderedDepartureFlights.Count == 0)
        {
            return DeepReassignmentEvaluation.Rejected("복구 큐에 항공편이 없습니다.", Array.Empty<ReassignAffectedFlight>());
        }

        var queueFlightSet = new HashSet<string>(orderedDepartureFlights, StringComparer.OrdinalIgnoreCase);
        if (queueFlightSet.Count != orderedDepartureFlights.Count)
        {
            return DeepReassignmentEvaluation.Rejected("복구 큐에 중복 항공편이 있습니다.", Array.Empty<ReassignAffectedFlight>());
        }

        var reservedSlots = new HashSet<TimeSpan>();
        var seedMoves = new List<SlotMove>(orderedDepartureFlights.Count);
        foreach (var flightNumber in orderedDepartureFlights)
        {
            var state = FindRotationState(flightNumber);
            if (IsArrivalFlight(state, flightNumber))
            {
                return DeepReassignmentEvaluation.Rejected("복구 큐에는 출발편만 넣을 수 있습니다.", Array.Empty<ReassignAffectedFlight>());
            }

            if (state.Phase == FlightPhase.Departed || state.Phase == FlightPhase.Diverted)
            {
                return DeepReassignmentEvaluation.Rejected("이미 종료된 항공편은 복구 큐에 넣을 수 없습니다.", Array.Empty<ReassignAffectedFlight>());
            }

            var earliestSlot = RoundUpToSlot(Max(_clock.CurrentTime + TimeSpan.FromMinutes(5), GetOperationalReadyForDepartureTime(state)));
            if (!TryFindNextRecoverySlot(earliestSlot, queueFlightSet, reservedSlots, out var assignedSlot))
            {
                return DeepReassignmentEvaluation.Rejected("복구 큐를 배정할 남은 슬롯이 없습니다.", Array.Empty<ReassignAffectedFlight>());
            }

            reservedSlots.Add(assignedSlot);
            seedMoves.Add(new SlotMove(flightNumber, assignedSlot));
        }

        return BuildDeepEvaluation(seedMoves, orderedDepartureFlights);
    }

    private bool TryFindNextRecoverySlot(TimeSpan earliestSlot, ISet<string> queueFlights, ISet<TimeSpan> reservedSlots, out TimeSpan assignedSlot)
    {
        for (var slot = earliestSlot; slot <= _scenario.EndTime; slot += TimeSpan.FromMinutes(5))
        {
            if (reservedSlots.Contains(slot) || IsRunwayClosedAt(slot))
            {
                continue;
            }

            var occupyingAssignment = _slotTable.GetAllAssignments().FirstOrDefault(assignment => assignment.SlotTime == slot);
            if (occupyingAssignment is not null && !queueFlights.Contains(occupyingAssignment.FlightNumber))
            {
                continue;
            }

            assignedSlot = slot;
            return true;
        }

        assignedSlot = TimeSpan.Zero;
        return false;
    }

    private static IReadOnlyList<string> NormalizeFlightOrder(IEnumerable<string> flightNumbers)
    {
        return (flightNumbers ?? throw new ArgumentNullException(nameof(flightNumbers)))
            .Where(flightNumber => !string.IsNullOrWhiteSpace(flightNumber))
            .Select(flightNumber => flightNumber.Trim())
            .ToArray();
    }

    private DeepReassignmentEvaluation EvaluateDeepRotationShift(FlightRotationState state, int deltaMinutes)
    {
        var affectedFlights = BuildShiftAffectedFlights(state, deltaMinutes);
        if (HasFuelExceeded(affectedFlights))
        {
            return DeepReassignmentEvaluation.Rejected("연료 부족", affectedFlights);
        }

        if (deltaMinutes % 5 != 0)
        {
            return DeepReassignmentEvaluation.Rejected("로테이션 시프트는 5분 단위여야 합니다.", affectedFlights);
        }

        if (HasStandOccupancyStarted(state))
        {
            return DeepReassignmentEvaluation.Rejected("이미 점유가 시작된 로테이션은 시프트할 수 없습니다.", affectedFlights);
        }

        if (state.Phase != FlightPhase.Scheduled)
        {
            return DeepReassignmentEvaluation.Rejected("이미 착륙한 로테이션은 시프트할 수 없습니다.", affectedFlights);
        }

        var currentDepartureSlot = _slotTable.GetAssignedSlot(state.Plan.DepartureFlightNumber);
        if (!currentDepartureSlot.HasValue)
        {
            return DeepReassignmentEvaluation.Rejected("출발 슬롯이 없는 로테이션은 시프트할 수 없습니다.", affectedFlights);
        }

        var delta = TimeSpan.FromMinutes(deltaMinutes);
        var newArrivalSlot = state.AssignedArrivalSlotTime + delta;
        var newDepartureSlot = currentDepartureSlot.Value + delta;
        if (newArrivalSlot < TimeSpan.Zero || newDepartureSlot < TimeSpan.Zero)
        {
            return DeepReassignmentEvaluation.Rejected("시나리오 시작 전 슬롯으로는 시프트할 수 없습니다.", affectedFlights);
        }

        var arrivalLowerBound = GetArrivalReassignLowerBound(state);
        if (newArrivalSlot < arrivalLowerBound)
        {
            return DeepReassignmentEvaluation.Rejected("도착 슬롯은 현재 시각 또는 실제 ETA보다 앞당길 수 없습니다.", affectedFlights);
        }

        if (WouldOverlapShiftedStandPlan(state, newArrivalSlot, newDepartureSlot))
        {
            return DeepReassignmentEvaluation.Rejected("PlannedOverlap", affectedFlights);
        }

        return BuildDeepEvaluation(
            new[]
            {
                new SlotMove(state.Plan.ArrivalFlightNumber, newArrivalSlot),
                new SlotMove(state.Plan.DepartureFlightNumber, newDepartureSlot),
            },
            new[] { state.Plan.ArrivalFlightNumber, state.Plan.DepartureFlightNumber });
    }

    private DeepReassignmentEvaluation BuildDeepEvaluation(IReadOnlyList<SlotMove> seedMoves, IEnumerable<string> primaryFlights)
    {
        var primaryFlightSet = new HashSet<string>(primaryFlights, StringComparer.OrdinalIgnoreCase);
        var originalSlotTimes = _slotTable.GetAllAssignments()
            .ToDictionary(assignment => assignment.FlightNumber, assignment => assignment.SlotTime, StringComparer.OrdinalIgnoreCase);
        var finalSlotTimes = originalSlotTimes
            .ToDictionary(item => item.Key, item => (TimeSpan?)item.Value, StringComparer.OrdinalIgnoreCase);

        foreach (var move in seedMoves)
        {
            if (!originalSlotTimes.ContainsKey(move.FlightNumber))
            {
                return DeepReassignmentEvaluation.Rejected("기존 슬롯 배정이 없습니다.", Array.Empty<ReassignAffectedFlight>());
            }

            if (move.SlotTime < TimeSpan.Zero)
            {
                return DeepReassignmentEvaluation.Rejected("시나리오 시작 전 슬롯으로는 이동할 수 없습니다.", Array.Empty<ReassignAffectedFlight>());
            }
        }

        var duplicateSeed = seedMoves.GroupBy(move => move.SlotTime).FirstOrDefault(group => group.Count() > 1);
        if (duplicateSeed is not null)
        {
            return DeepReassignmentEvaluation.Rejected($"여러 편이 같은 슬롯 {duplicateSeed.Key:hh\\:mm} 으로 이동하려 합니다.", Array.Empty<ReassignAffectedFlight>());
        }

        foreach (var move in seedMoves)
        {
            finalSlotTimes[move.FlightNumber] = null;
        }

        foreach (var move in seedMoves)
        {
            if (!MoveWithSlotCascade(move.FlightNumber, move.SlotTime, finalSlotTimes, out var rejectionReason))
            {
                var unchangedAffected = BuildDeepAffectedFlights(originalSlotTimes, originalSlotTimes, primaryFlightSet, out var unchangedArrivalDelays);
                return new DeepReassignmentEvaluation(false, rejectionReason, unchangedAffected, originalSlotTimes, originalSlotTimes, unchangedArrivalDelays);
            }
        }

        var compactFinalSlotTimes = new Dictionary<string, TimeSpan>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in finalSlotTimes)
        {
            if (!item.Value.HasValue)
            {
                return DeepReassignmentEvaluation.Rejected("슬롯 캐스케이드 계산 중 빈 슬롯 배정이 남았습니다.", Array.Empty<ReassignAffectedFlight>());
            }

            compactFinalSlotTimes[item.Key] = item.Value.Value;
        }

        var affectedFlights = BuildDeepAffectedFlights(originalSlotTimes, compactFinalSlotTimes, primaryFlightSet, out var finalArrivalDelays);
        if (HasFuelExceeded(affectedFlights))
        {
            return new DeepReassignmentEvaluation(false, "연료 부족", affectedFlights, originalSlotTimes, compactFinalSlotTimes, finalArrivalDelays);
        }

        return new DeepReassignmentEvaluation(true, null, affectedFlights, originalSlotTimes, compactFinalSlotTimes, finalArrivalDelays);
    }

    private bool MoveWithSlotCascade(string flightNumber, TimeSpan slotTime, IDictionary<string, TimeSpan?> finalSlotTimes, out string? rejectionReason)
    {
        if (slotTime > _scenario.EndTime)
        {
            rejectionReason = "커퓨 또는 시나리오 종료 시각 이후 슬롯입니다.";
            return false;
        }

        var occupyingFlight = finalSlotTimes
            .FirstOrDefault(item =>
                item.Value.HasValue &&
                item.Value.Value == slotTime &&
                !string.Equals(item.Key, flightNumber, StringComparison.OrdinalIgnoreCase))
            .Key;

        if (!string.IsNullOrWhiteSpace(occupyingFlight) &&
            !MoveWithSlotCascade(occupyingFlight, slotTime + TimeSpan.FromMinutes(5), finalSlotTimes, out rejectionReason))
        {
            return false;
        }

        finalSlotTimes[flightNumber] = slotTime;
        rejectionReason = null;
        return true;
    }

    private IReadOnlyList<ReassignAffectedFlight> BuildDeepAffectedFlights(
        IReadOnlyDictionary<string, TimeSpan> originalSlotTimes,
        IReadOnlyDictionary<string, TimeSpan> finalSlotTimes,
        ISet<string> primaryFlights,
        out IReadOnlyDictionary<string, int> finalArrivalDelays)
    {
        var originalImpacts = CalculateDeepFlightImpacts(originalSlotTimes);
        var finalImpacts = CalculateDeepFlightImpacts(finalSlotTimes);
        finalArrivalDelays = _rotationStates.ToDictionary(
            state => state.Plan.ArrivalFlightNumber,
            state => finalImpacts.TryGetValue(state.Plan.ArrivalFlightNumber, out var impact) ? impact.PredictedDelayMinutes : state.CurrentArrivalDelayMinutes,
            StringComparer.OrdinalIgnoreCase);

        return finalImpacts
            .OrderBy(item => item.Value.ActualTime)
            .ThenBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
            .Where(item =>
                primaryFlights.Contains(item.Key) ||
                !originalImpacts.TryGetValue(item.Key, out var originalImpact) ||
                item.Value.ActualDeltaMinutes(originalImpact) != 0 ||
                originalSlotTimes.TryGetValue(item.Key, out var originalSlot) && finalSlotTimes.TryGetValue(item.Key, out var finalSlot) && originalSlot != finalSlot)
            .Select(item =>
            {
                originalImpacts.TryGetValue(item.Key, out var originalImpact);
                var delta = originalImpact is null ? 0 : item.Value.ActualDeltaMinutes(originalImpact);
                var state = FindRotationState(item.Key);
                var isArrival = IsArrivalFlight(state, item.Key);
                var holdingDelay = isArrival
                    ? Math.Max(0, (int)Math.Ceiling((finalSlotTimes[item.Key] + TimeSpan.FromMinutes(state.CurrentArrivalDelayMinutes) - state.Plan.ArrivalSlotTime).TotalMinutes))
                    : 0;
                return new ReassignAffectedFlight(
                    item.Key,
                    delta,
                    item.Value.PredictedDelayMinutes,
                    item.Value.ActualTime > _scenario.EndTime,
                    primaryFlights.Contains(item.Key) ? 0 : 1,
                    holdingDelay,
                    isArrival ? state.Plan.HoldingBudgetMinutes : 0);
            })
            .ToArray();
    }

    private IReadOnlyDictionary<string, FlightImpact> CalculateDeepFlightImpacts(IReadOnlyDictionary<string, TimeSpan> slotTimesByFlight)
    {
        var impacts = new Dictionary<string, FlightImpact>(StringComparer.OrdinalIgnoreCase);
        foreach (var aircraftGroup in _rotationStates
            .GroupBy(state => state.Plan.AircraftId, StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
        {
            FlightRotationState? previousState = null;
            FlightImpact? previousDepartureImpact = null;
            foreach (var state in aircraftGroup.OrderBy(state => state.Plan.ArrivalSlotTime).ThenBy(state => state.Plan.RotationId, StringComparer.OrdinalIgnoreCase))
            {
                if (!slotTimesByFlight.TryGetValue(state.Plan.ArrivalFlightNumber, out var arrivalSlot))
                {
                    previousState = state;
                    previousDepartureImpact = null;
                    continue;
                }

                var arrivalActual = arrivalSlot + TimeSpan.FromMinutes(state.CurrentArrivalDelayMinutes);
                if (previousState is not null && previousDepartureImpact is not null)
                {
                    var previousDepartureSlot = _slotTable.GetAssignedSlot(previousState.Plan.DepartureFlightNumber) ?? previousState.Plan.DepartureSlotTime;
                    if (previousDepartureSlot.HasValue)
                    {
                        var plannedAirborneGap = state.Plan.ArrivalSlotTime - previousDepartureSlot.Value;
                        if (plannedAirborneGap < TimeSpan.Zero)
                        {
                            plannedAirborneGap = TimeSpan.Zero;
                        }

                        var earliestArrivalFromAircraft = previousDepartureImpact.ActualTime + plannedAirborneGap;
                        if (earliestArrivalFromAircraft > arrivalActual)
                        {
                            arrivalActual = earliestArrivalFromAircraft;
                        }
                    }
                }

                var arrivalDelay = Math.Max(0, (int)Math.Ceiling((arrivalActual - arrivalSlot).TotalMinutes));
                impacts[state.Plan.ArrivalFlightNumber] = new FlightImpact(arrivalActual, arrivalDelay);

                if (slotTimesByFlight.TryGetValue(state.Plan.DepartureFlightNumber, out var departureSlot))
                {
                    var readyAt = arrivalActual + TimeSpan.FromMinutes(state.Plan.MinimumTurnaroundMinutes + GetProjectedTurnaroundPenaltyMinutes(state));
                    var departureActual = departureSlot > readyAt ? departureSlot : readyAt;
                    var departureDelay = Math.Max(0, (int)Math.Ceiling((departureActual - departureSlot).TotalMinutes));
                    previousDepartureImpact = new FlightImpact(departureActual, departureDelay);
                    impacts[state.Plan.DepartureFlightNumber] = previousDepartureImpact;
                }
                else
                {
                    previousDepartureImpact = null;
                }

                previousState = state;
            }
        }

        return impacts;
    }

    private void ApplyDeepEvaluation(DeepReassignmentEvaluation evaluation, params string[] primaryFlights)
    {
        var changedSlotTimes = evaluation.FinalSlotTimesByFlight
            .Where(item => evaluation.OriginalSlotTimesByFlight.TryGetValue(item.Key, out var originalSlot) && originalSlot != item.Value)
            .ToDictionary(item => item.Key, item => item.Value, StringComparer.OrdinalIgnoreCase);
        var changedFlightSet = new HashSet<string>(changedSlotTimes.Keys, StringComparer.OrdinalIgnoreCase);
        var originalArrivalDelays = _rotationStates.ToDictionary(
            state => state.Plan.ArrivalFlightNumber,
            state => state.CurrentArrivalDelayMinutes,
            StringComparer.OrdinalIgnoreCase);

        if (!_slotTable.TryReassignMany(changedSlotTimes, _clock.CurrentTime, out var rejectionReason))
        {
            throw new InvalidOperationException(rejectionReason);
        }

        foreach (var state in _rotationStates)
        {
            if (evaluation.FinalSlotTimesByFlight.TryGetValue(state.Plan.ArrivalFlightNumber, out var arrivalSlot))
            {
                state.AssignedArrivalSlotTime = arrivalSlot;
            }

            if (evaluation.FinalArrivalDelaysByFlight.TryGetValue(state.Plan.ArrivalFlightNumber, out var arrivalDelay))
            {
                state.CurrentArrivalDelayMinutes = arrivalDelay;
            }

            var arrivalDelayChanged =
                originalArrivalDelays.TryGetValue(state.Plan.ArrivalFlightNumber, out var originalArrivalDelay) &&
                evaluation.FinalArrivalDelaysByFlight.TryGetValue(state.Plan.ArrivalFlightNumber, out var finalArrivalDelay) &&
                originalArrivalDelay != finalArrivalDelay;
            var slotChanged =
                changedFlightSet.Contains(state.Plan.ArrivalFlightNumber) ||
                changedFlightSet.Contains(state.Plan.DepartureFlightNumber);

            if (state.Phase != FlightPhase.Departed && (slotChanged || arrivalDelayChanged))
            {
                RefreshPredictedTurnaroundWarning(state);
            }
        }

        var primaryFlightSet = new HashSet<string>(primaryFlights, StringComparer.OrdinalIgnoreCase);
        foreach (var item in changedSlotTimes.OrderBy(item => item.Value).ThenBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (primaryFlightSet.Contains(item.Key))
            {
                continue;
            }

            EmitEvent("SlotCascadeShifted", new[]
            {
                SimEventField.FromString("flight", item.Key),
                SimEventField.FromString("runway", _scenario.RunwayId),
                SimEventField.FromString("fromSlot", evaluation.OriginalSlotTimesByFlight[item.Key].ToString(@"hh\:mm")),
                SimEventField.FromString("toSlot", item.Value.ToString(@"hh\:mm")),
                SimEventField.FromString("reason", "DeepPreviewCascade"),
            });
        }
    }

    private void RefreshPredictedTurnaroundWarning(FlightRotationState state)
    {
        var departureSlot = _slotTable.GetAssignedSlot(state.Plan.DepartureFlightNumber);
        if (!departureSlot.HasValue || departureSlot.Value >= GetOperationalReadyForDepartureTime(state))
        {
            if (state.TurnaroundWarningEmitted)
            {
                state.TurnaroundWarningEmitted = false;
                EmitEvent("TurnAroundWarningCleared", new[]
                {
                    SimEventField.FromString("arrivalFlight", state.Plan.ArrivalFlightNumber),
                    SimEventField.FromString("departureFlight", state.Plan.DepartureFlightNumber),
                    SimEventField.FromString("aircraft", state.Plan.AircraftId),
                    SimEventField.FromString("slot", departureSlot?.ToString(@"hh\:mm") ?? string.Empty),
                    SimEventField.FromString("readyAt", GetOperationalReadyForDepartureTime(state).ToString(@"hh\:mm")),
                    SimEventField.FromNumber("slackMin", departureSlot.HasValue ? Math.Max(0, (int)(departureSlot.Value - GetOperationalReadyForDepartureTime(state)).TotalMinutes) : 0),
                });
            }

            return;
        }

        TryEmitPredictedTurnaroundWarning(state);
    }

    private static int CalculateDepartureDelayMinutes(TimeSpan readyForDepartureTime, TimeSpan? departureSlot)
    {
        if (!departureSlot.HasValue)
        {
            return 0;
        }

        return Math.Max(0, (int)(readyForDepartureTime - departureSlot.Value).TotalMinutes);
    }

    private static int CalculateSavedDelayMinutes(IEnumerable<ReassignAffectedFlight> affectedFlights)
    {
        return affectedFlights
            .Where(flight => flight.DelayDeltaMinutes < 0)
            .Sum(flight => -flight.DelayDeltaMinutes);
    }

    private static int GetCurrentHoldingDelayMinutes(FlightRotationState state)
    {
        return Math.Max(0, state.CurrentArrivalDelayMinutes);
    }

    private static bool IsFuelLow(int holdingMinutes, int budgetMinutes)
    {
        return budgetMinutes > 0 && budgetMinutes - holdingMinutes <= Math.Ceiling(budgetMinutes * 0.2d);
    }

    private static bool HasFuelExceeded(IEnumerable<ReassignAffectedFlight> affectedFlights)
    {
        return affectedFlights.Any(flight => flight.IsFuelExceeded);
    }

    private TimeSpan GetArrivalReassignLowerBound(FlightRotationState state)
    {
        var etaLowerBound = state.Plan.ArrivalSlotTime + TimeSpan.FromMinutes(state.CurrentArrivalDelayMinutes);
        return Max(_clock.CurrentTime, etaLowerBound);
    }

    private static TimeSpan Max(TimeSpan left, TimeSpan right)
    {
        return left > right ? left : right;
    }

    private static TimeSpan RoundUpToSlot(TimeSpan value)
    {
        var slotTicks = TimeSpan.FromMinutes(5).Ticks;
        var roundedTicks = ((value.Ticks + slotTicks - 1) / slotTicks) * slotTicks;
        return TimeSpan.FromTicks(roundedTicks);
    }

    private bool IsRunwayClosedAt(TimeSpan time)
    {
        return _scenario.RunwayClosures.Any(closure => time >= closure.StartTime && time < closure.EndTime);
    }

    private int CountAssignedSlots(TimeSpan startTime, TimeSpan endTime)
    {
        return _slotTable.GetAllAssignments().Count(assignment => assignment.SlotTime >= startTime && assignment.SlotTime < endTime);
    }

    private static string ExtractFlightPrefix(string flightNumber)
    {
        var letters = new string(flightNumber.TakeWhile(char.IsLetter).ToArray());
        if (!string.IsNullOrWhiteSpace(letters))
        {
            return letters;
        }

        return flightNumber.Length >= 2 ? flightNumber[..2] : flightNumber;
    }

    private BoardFlightSnapshot BuildArrivalSnapshot(FlightRotationState state)
    {
        var delayMinutes = state.CurrentArrivalDelayMinutes;
        var visualStatus = state.Phase == FlightPhase.Scheduled
            ? GetDelayVisualStatus(delayMinutes)
            : state.Phase == FlightPhase.Diverted ? BoardFlightVisualStatus.Cancelled : BoardFlightVisualStatus.Done;
        var onboardWaitMinutes = GetCurrentOnboardWaitMinutes(state);
        var departureDelayMinutes = CalculateDepartureDelayMinutes(GetOperationalReadyForDepartureTime(state), _slotTable.GetAssignedSlot(state.Plan.DepartureFlightNumber));
        var delayPenalty = CalculateDelaySatisfactionPenalty(departureDelayMinutes);
        var onboardWaitPenalty = CalculateOnboardWaitSatisfactionPenalty(onboardWaitMinutes);
        var remotePenalty = GetRemoteStandSatisfactionPenalty(state);
        var satisfactionScore = CalculateSatisfactionScore(delayPenalty, onboardWaitPenalty, remotePenalty);

        var statusText = state.Phase switch
        {
            FlightPhase.Scheduled when delayMinutes > 0 => $"지연 +{delayMinutes}m",
            FlightPhase.Diverted => "결항",
            FlightPhase.Landed when HasStandModel && string.IsNullOrWhiteSpace(state.CurrentStandId) => "게이트 대기",
            FlightPhase.Scheduled => BuildInboundStatusText(state),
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
            expectedWaitMinutes: null,
            state.PassengerCount,
            state.PassengerPhase,
            GetAssignedStandId(state),
            GetAssignedStandTypeValue(state),
            onboardWaitMinutes,
            satisfactionScore,
            delayPenalty,
            onboardWaitPenalty,
            remotePenalty,
            state.InboundStatus,
            BuildInboundStatusText(state),
            state.ActualArrivalTime);
    }

    private BoardFlightSnapshot BuildDepartureSnapshot(FlightRotationState state)
    {
        var departureSlot = _slotTable.GetAssignedSlot(state.Plan.DepartureFlightNumber);
        var delayMinutes = CalculateDepartureDelayMinutes(GetOperationalReadyForDepartureTime(state), departureSlot);
        var waitingReason = GetWaitingReason(state, departureSlot);
        var expectedWaitMinutes = GetExpectedWaitMinutes(state, departureSlot, waitingReason);
        var visualStatus = GetDepartureVisualStatus(state, departureSlot, delayMinutes, waitingReason);
        var onboardWaitMinutes = GetCurrentOnboardWaitMinutes(state);
        var delayPenalty = CalculateDelaySatisfactionPenalty(delayMinutes);
        var onboardWaitPenalty = CalculateOnboardWaitSatisfactionPenalty(onboardWaitMinutes);
        var remotePenalty = GetRemoteStandSatisfactionPenalty(state);
        var satisfactionScore = CalculateSatisfactionScore(delayPenalty, onboardWaitPenalty, remotePenalty);

        return new BoardFlightSnapshot(
            state.Plan.RotationId,
            state.Plan.AircraftId,
            state.Plan.DepartureFlightNumber,
            state.Plan.ArrivalFlightNumber,
            _scenario.RunwayId,
            RunwayOperationType.Departure,
            departureSlot ?? state.Plan.DepartureSlotTime ?? GetOperationalReadyForDepartureTime(state),
            state.Phase,
            visualStatus,
            delayMinutes,
            state.Phase == FlightPhase.Departed,
            GetDepartureStatusText(state, waitingReason, delayMinutes),
            waitingReason,
            expectedWaitMinutes,
            state.PassengerCount,
            state.PassengerPhase,
            GetAssignedStandId(state),
            GetAssignedStandTypeValue(state),
            onboardWaitMinutes,
            satisfactionScore,
            delayPenalty,
            onboardWaitPenalty,
            remotePenalty,
            state.InboundStatus,
            BuildInboundStatusText(state),
            state.ActualArrivalTime);
    }

    private static string BuildInboundStatusText(FlightRotationState state)
    {
        if (state.CurrentArrivalDelayMinutes > 0 && state.InboundStatus is InboundFlightStatus.Scheduled or InboundFlightStatus.EnRoute)
        {
            return $"지연 +{state.CurrentArrivalDelayMinutes}m";
        }

        return state.InboundStatus switch
        {
            InboundFlightStatus.Scheduled => "예정",
            InboundFlightStatus.EnRoute => "✈ 운항 중",
            InboundFlightStatus.Landed => "도착 완료",
            InboundFlightStatus.Cancelled => "결항",
            _ => "-",
        };
    }

    private static string FormatInboundStatus(InboundFlightStatus status)
    {
        return status switch
        {
            InboundFlightStatus.Scheduled => "scheduled",
            InboundFlightStatus.EnRoute => "en-route",
            InboundFlightStatus.Landed => "landed",
            InboundFlightStatus.Cancelled => "cancelled",
            _ => "none",
        };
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

    private string? GetWaitingReason(FlightRotationState state, TimeSpan? departureSlot)
    {
        if (state.Phase == FlightPhase.Landed && string.IsNullOrWhiteSpace(state.CurrentStandId))
        {
            return "게이트 대기";
        }

        if (IsBusQueueWaiting(state))
        {
            return "BusQueue";
        }

        if (!departureSlot.HasValue)
        {
            return "출발 슬롯 대기";
        }

        if (GetOperationalReadyForDepartureTime(state) > departureSlot.Value)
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

        var expectedReadyAt = GetExpectedReadyForDepartureTime(state);
        return Math.Max(0, (int)Math.Ceiling((expectedReadyAt - _clock.CurrentTime).TotalMinutes));
    }

    private BoardBusFleetSnapshot? BuildBusFleetSnapshot()
    {
        if (!HasBusFleetModel || _scenario.BusFleet is null)
        {
            return null;
        }

        return new BoardBusFleetSnapshot(
            _scenario.BusFleet.Count,
            _activeBusTrips.Count,
            _scenario.BusFleet.Count - _activeBusTrips.Count,
            _busQueue.Count);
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

    private void TryApplyRecoveryFlightTime(FlightRotationState departedState, TimeSpan departureSlot, int departureDelayMinutes)
    {
        if (departureDelayMinutes < 15)
        {
            return;
        }

        var nextState = _rotationStates
            .Where(state =>
                !ReferenceEquals(state, departedState) &&
                state.Phase == FlightPhase.Scheduled &&
                !state.RecoveryApplied &&
                state.Plan.RecoveryProfile == RecoveryProfile.Aggressive &&
                string.Equals(state.Plan.AircraftId, departedState.Plan.AircraftId, StringComparison.OrdinalIgnoreCase) &&
                state.Plan.ArrivalSlotTime > departureSlot)
            .OrderBy(state => state.Plan.ArrivalSlotTime)
            .FirstOrDefault();
        if (nextState is null || nextState.CurrentArrivalDelayMinutes <= 0)
        {
            return;
        }

        var scheduledFlightTime = nextState.Plan.ArrivalSlotTime - departureSlot;
        if (scheduledFlightTime <= TimeSpan.Zero)
        {
            return;
        }

        var recoveryPercent = _rng.NextInt(5, 11);
        var rawSavedMinutes = Math.Max(1, (int)Math.Round(scheduledFlightTime.TotalMinutes * recoveryPercent / 100.0d, MidpointRounding.AwayFromZero));
        var savedMinutes = Math.Min(rawSavedMinutes, nextState.CurrentArrivalDelayMinutes);
        if (savedMinutes <= 0)
        {
            return;
        }

        var originalDelayMinutes = nextState.CurrentArrivalDelayMinutes;
        nextState.CurrentArrivalDelayMinutes -= savedMinutes;
        nextState.RecoveryApplied = true;
        nextState.TurnaroundWarningEmitted = false;

        EmitEvent("RecoveryFlightTime", new[]
        {
            SimEventField.FromString("flight", nextState.Plan.ArrivalFlightNumber),
            SimEventField.FromString("aircraft", nextState.Plan.AircraftId),
            SimEventField.FromString("previousFlight", departedState.Plan.DepartureFlightNumber),
            SimEventField.FromString("profile", FormatRecoveryProfile(nextState.Plan.RecoveryProfile)),
            SimEventField.FromNumber("savedMin", savedMinutes),
            SimEventField.FromNumber("originalDelayMin", originalDelayMinutes),
            SimEventField.FromNumber("delayMin", nextState.CurrentArrivalDelayMinutes),
        });

        TryEmitPredictedTurnaroundWarning(nextState);
    }

    private void TryEmitPredictedTurnaroundWarning(FlightRotationState state)
    {
        var departureSlot = _slotTable.GetAssignedSlot(state.Plan.DepartureFlightNumber);
        if (state.TurnaroundWarningEmitted || !departureSlot.HasValue || departureSlot.Value >= GetOperationalReadyForDepartureTime(state))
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
            SimEventField.FromString("readyAt", GetOperationalReadyForDepartureTime(state).ToString(@"hh\:mm")),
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

        if (state.StandOverlapHoldActive)
        {
            return false;
        }

        StandDefinition? preferredStand = null;
        var hasPreferredStand = !string.IsNullOrWhiteSpace(state.PreferredStandId) &&
                                _standsById.TryGetValue(state.PreferredStandId, out preferredStand);
        var plannedStand = hasPreferredStand ? preferredStand : SelectRuntimeStand(state);

        if (plannedStand is null || IsStandOccupiedByAnother(state, plannedStand.StandId))
        {
            if (hasPreferredStand && plannedStand is not null)
            {
                EnterStandOverlapHold(state, plannedStand.StandId);
                return false;
            }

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

        state.PreferredStandId = plannedStand.StandId;
        ApplyStandAssignment(state, plannedStand, "Automatic");
        state.NoGateAvailableHoldEmitted = false;
        return true;
    }

    private void EnterStandOverlapHold(FlightRotationState state, string standId)
    {
        state.StandOverlapHoldActive = true;
        state.StandOverlapHoldStandId = standId;
        state.StandOverlapHoldStartedAt ??= _clock.CurrentTime;

        if (state.StandOverlapMaterializedEmitted)
        {
            return;
        }

        state.StandOverlapMaterializedEmitted = true;
        var occupyingState = FindOccupyingStandState(state, standId);
        EmitEvent("StandOverlapMaterialized", new[]
        {
            SimEventField.FromString("level", "WARN"),
            SimEventField.FromString("arrivalFlight", state.Plan.ArrivalFlightNumber),
            SimEventField.FromString("departureFlight", state.Plan.DepartureFlightNumber),
            SimEventField.FromString("aircraft", state.Plan.AircraftId),
            SimEventField.FromString("stand", standId),
            SimEventField.FromString("occupiedBy", occupyingState?.Plan.DepartureFlightNumber ?? string.Empty),
            SimEventField.FromString("holdStartedAt", state.StandOverlapHoldStartedAt.Value.ToString(@"hh\:mm")),
        });
        EmitEvent("TaxiHold", new[]
        {
            SimEventField.FromString("flight", state.Plan.ArrivalFlightNumber),
            SimEventField.FromString("aircraft", state.Plan.AircraftId),
            SimEventField.FromString("reason", "StandOverlapMaterialized"),
            SimEventField.FromString("stand", standId),
        });
    }

    private StandDefinition? SelectRuntimeStand(FlightRotationState state)
    {
        return _scenario.Stands
            .Where(stand => !IsStandOccupiedByAnother(state, stand.StandId))
            .Select(stand => new StandSelection(stand, GetStandPenaltyMinutes(state, stand)))
            .OrderBy(selection => selection.PenaltyMinutes)
            .ThenBy(selection => GetStandPreferenceOrder(selection.Stand.Type))
            .ThenBy(selection => selection.Stand.StandId, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault()
            ?.Stand;
    }

    private void StartTurnaround(FlightRotationState state, TimeSpan startedAt)
    {
        if (state.TurnaroundStartedAt.HasValue)
        {
            return;
        }

        CompleteOnboardWaiting(state, startedAt);
        state.TurnaroundStartedAt = startedAt;
        if (!string.IsNullOrWhiteSpace(state.CurrentStandId))
        {
            state.StandOccupancyStartedAt ??= startedAt;
        }

        state.Phase = FlightPhase.TurnAround;
        EmitEvent("TurnAroundStarted", BuildTurnaroundStartedFields(state));
        EnterPassengerPhase(state, PassengerPhase.Deplaning);
        if (IsRemoteStand(state))
        {
            EnsureBusTripsQueued(state, BusServiceStage.Deplaning);
        }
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
        var overlapHoldStartedAt = state.StandOverlapHoldStartedAt;
        var overlapHoldStandId = state.StandOverlapHoldStandId;
        var penaltyMinutes = GetStandPenaltyMinutes(state, stand);
        state.PreferredStandId = stand.StandId;
        state.CurrentStandId = stand.StandId;
        state.CurrentStandType = stand.Type;
        state.CurrentStandPenaltyMinutes = penaltyMinutes;
        state.StandAssignedAt = _clock.CurrentTime;
        state.StandOverlapHoldActive = false;
        state.StandOverlapHoldStartedAt = null;
        state.StandOverlapHoldStandId = null;
        EmitStandAssigned(state, stand, penaltyMinutes, mode);

        if (overlapHoldStartedAt.HasValue)
        {
            EmitEvent("StandOverlapResolved", new[]
            {
                SimEventField.FromString("arrivalFlight", state.Plan.ArrivalFlightNumber),
                SimEventField.FromString("departureFlight", state.Plan.DepartureFlightNumber),
                SimEventField.FromString("aircraft", state.Plan.AircraftId),
                SimEventField.FromString("heldStand", overlapHoldStandId ?? string.Empty),
                SimEventField.FromString("assignedStand", stand.StandId),
                SimEventField.FromString("holdStartedAt", overlapHoldStartedAt.Value.ToString(@"hh\:mm")),
                SimEventField.FromString("resolvedAt", _clock.CurrentTime.ToString(@"hh\:mm")),
                SimEventField.FromNumber("holdMinutes", Math.Max(0, (int)Math.Ceiling((_clock.CurrentTime - overlapHoldStartedAt.Value).TotalMinutes))),
            });
        }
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
        state.StandOccupancyStartedAt = null;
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

    private StandSelection? SelectPlannedStand(FlightRotationState state, IReadOnlyDictionary<string, List<StandPlanWindow>>? plannedWindows = null)
    {
        if (_scenario.Stands.Count == 0)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(state.PreferredStandId))
        {
            var preferred = _scenario.Stands.SingleOrDefault(stand => string.Equals(stand.StandId, state.PreferredStandId, StringComparison.OrdinalIgnoreCase));
            if (preferred is not null && !WouldOverlapStandPlan(state, preferred.StandId, plannedWindows))
            {
                return new StandSelection(preferred, GetStandPenaltyMinutes(state, preferred));
            }
        }

        return _scenario.Stands
            .Select(stand => new StandSelection(stand, GetStandPenaltyMinutes(state, stand)))
            .Where(selection => !WouldOverlapStandPlan(state, selection.Stand.StandId, plannedWindows))
            .OrderBy(selection => selection.PenaltyMinutes)
            .ThenBy(selection => GetStandPreferenceOrder(selection.Stand.Type))
            .ThenBy(selection => selection.Stand.StandId, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }

    private void AddStandPlanWindow(IDictionary<string, List<StandPlanWindow>> plannedWindows, string standId, FlightRotationState state)
    {
        if (!plannedWindows.TryGetValue(standId, out var windows))
        {
            windows = new List<StandPlanWindow>();
            plannedWindows[standId] = windows;
        }

        windows.Add(GetBufferedStandPlanWindow(state));
    }

    private bool WouldOverlapStandPlan(
        FlightRotationState currentState,
        string standId,
        IReadOnlyDictionary<string, List<StandPlanWindow>>? plannedWindows = null)
    {
        var target = GetBufferedStandPlanWindow(currentState);
        if (plannedWindows is not null)
        {
            return plannedWindows.TryGetValue(standId, out var windows) &&
                   windows.Any(window => target.Overlaps(window));
        }

        return _rotationStates.Any(state =>
            !ReferenceEquals(state, currentState) &&
            string.Equals(state.CurrentStandId ?? state.PreferredStandId, standId, StringComparison.OrdinalIgnoreCase) &&
            state.Phase != FlightPhase.Departed &&
            target.Overlaps(GetBufferedStandPlanWindow(state)));
    }

    private bool WouldOverlapShiftedStandPlan(FlightRotationState currentState, TimeSpan shiftedArrivalSlot, TimeSpan shiftedDepartureSlot)
    {
        var standId = currentState.CurrentStandId ?? currentState.PreferredStandId;
        if (string.IsNullOrWhiteSpace(standId))
        {
            return false;
        }

        var target = GetBufferedShiftedStandPlanWindow(currentState, shiftedArrivalSlot, shiftedDepartureSlot);
        return _rotationStates.Any(state =>
            !ReferenceEquals(state, currentState) &&
            string.Equals(state.CurrentStandId ?? state.PreferredStandId, standId, StringComparison.OrdinalIgnoreCase) &&
            state.Phase != FlightPhase.Departed &&
            target.Overlaps(GetBufferedStandPlanWindow(state)));
    }

    private StandPlanWindow GetBufferedStandPlanWindow(FlightRotationState state)
    {
        var window = GetForecastStandWindow(state);
        return new StandPlanWindow(window.Start, window.End + StandPlanBuffer);
    }

    private StandPlanWindow GetBufferedShiftedStandPlanWindow(FlightRotationState state, TimeSpan shiftedArrivalSlot, TimeSpan shiftedDepartureSlot)
    {
        var start = shiftedArrivalSlot + TimeSpan.FromMinutes(state.CurrentArrivalDelayMinutes);
        var readyAt = start + TimeSpan.FromMinutes(state.Plan.MinimumTurnaroundMinutes + GetProjectedTurnaroundPenaltyMinutes(state));
        var end = shiftedDepartureSlot > readyAt ? shiftedDepartureSlot : readyAt;
        if (end <= start)
        {
            end = start + TimeSpan.FromMinutes(1);
        }

        return new StandPlanWindow(start, end + StandPlanBuffer);
    }

    private StandPlanWindow GetForecastStandWindow(FlightRotationState state)
    {
        var start = GetDisplayedStandStartTime(state);
        var end = GetDisplayedStandEndTime(state, GetProjectedTurnaroundPenaltyMinutes(state));
        return end > start
            ? new StandPlanWindow(start, end)
            : new StandPlanWindow(start, start + TimeSpan.FromMinutes(1));
    }

    private bool HasStandOverlapForecast(FlightRotationState currentState)
    {
        var standId = currentState.CurrentStandId ?? currentState.PreferredStandId;
        if (string.IsNullOrWhiteSpace(standId) || currentState.Phase == FlightPhase.Departed)
        {
            return false;
        }

        var currentWindow = GetForecastStandWindow(currentState);
        return _rotationStates.Any(state =>
            !ReferenceEquals(state, currentState) &&
            state.Phase != FlightPhase.Departed &&
            string.Equals(state.CurrentStandId ?? state.PreferredStandId, standId, StringComparison.OrdinalIgnoreCase) &&
            currentWindow.Overlaps(GetForecastStandWindow(state)));
    }

    private void EmitStandOverlapForecasts()
    {
        var assignedStates = _rotationStates
            .Where(state => state.Phase != FlightPhase.Departed && !string.IsNullOrWhiteSpace(state.CurrentStandId ?? state.PreferredStandId))
            .GroupBy(state => state.CurrentStandId ?? state.PreferredStandId!, StringComparer.OrdinalIgnoreCase);

        foreach (var group in assignedStates)
        {
            var states = group.OrderBy(state => GetForecastStandWindow(state).Start).ToArray();
            for (var leftIndex = 0; leftIndex < states.Length; leftIndex++)
            {
                for (var rightIndex = leftIndex + 1; rightIndex < states.Length; rightIndex++)
                {
                    var left = states[leftIndex];
                    var right = states[rightIndex];
                    var leftWindow = GetForecastStandWindow(left);
                    var rightWindow = GetForecastStandWindow(right);
                    if (!leftWindow.Overlaps(rightWindow))
                    {
                        continue;
                    }

                    var key = BuildStandOverlapForecastKey(group.Key, left, right);
                    if (!_standOverlapForecastKeys.Add(key))
                    {
                        continue;
                    }

                    EmitEvent("StandOverlapForecast", new[]
                    {
                        SimEventField.FromString("level", "WARN"),
                        SimEventField.FromString("stand", group.Key),
                        SimEventField.FromString("firstRotation", left.Plan.RotationId),
                        SimEventField.FromString("secondRotation", right.Plan.RotationId),
                        SimEventField.FromString("firstFlight", left.Plan.DepartureFlightNumber),
                        SimEventField.FromString("secondFlight", right.Plan.DepartureFlightNumber),
                        SimEventField.FromString("overlapStart", (leftWindow.Start > rightWindow.Start ? leftWindow.Start : rightWindow.Start).ToString(@"hh\:mm")),
                        SimEventField.FromString("overlapEnd", (leftWindow.End < rightWindow.End ? leftWindow.End : rightWindow.End).ToString(@"hh\:mm")),
                    });
                }
            }
        }
    }

    private static string BuildStandOverlapForecastKey(string standId, FlightRotationState first, FlightRotationState second)
    {
        var ordered = new[] { first.Plan.RotationId, second.Plan.RotationId }
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return $"{standId}:{ordered[0]}:{ordered[1]}";
    }

    private bool IsStandOccupiedByAnother(FlightRotationState currentState, string standId)
    {
        return FindOccupyingStandState(currentState, standId) is not null;
    }

    private FlightRotationState? FindOccupyingStandState(FlightRotationState currentState, string standId)
    {
        return _rotationStates.FirstOrDefault(state =>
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
        return state.StandOccupancyStartedAt ?? GetPlannedStandStartTime(state);
    }

    private TimeSpan GetDisplayedStandEndTime(FlightRotationState state, int penaltyMinutes)
    {
        var readyAt = GetOperationalReadyForDepartureTime(state);
        var departureSlot = _slotTable.GetAssignedSlot(state.Plan.DepartureFlightNumber) ?? state.Plan.DepartureSlotTime;
        if (!departureSlot.HasValue)
        {
            return readyAt;
        }

        return departureSlot.Value > readyAt ? departureSlot.Value : readyAt;
    }


    private int GetStandPenaltyMinutes(FlightRotationState state, StandDefinition stand)
    {
        if (stand.Type == StandType.Remote)
        {
            return 10;
        }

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

    private string? GetStandPenaltyReason(FlightRotationState state, StandDefinition stand)
    {
        var penaltyMinutes = GetStandPenaltyMinutes(state, stand);
        if (penaltyMinutes <= 0)
        {
            return null;
        }

        if (stand.Type == StandType.Remote)
        {
            return $"리모트 — 버스 +{penaltyMinutes}분";
        }

        if (stand.Type == StandType.ContactSingle)
        {
            return $"단일 브릿지 — 대형기 +{penaltyMinutes}분";
        }

        return $"스탠드 궁합 +{penaltyMinutes}분";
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

    private static string FormatRecoveryProfile(RecoveryProfile recoveryProfile)
    {
        return recoveryProfile switch
        {
            RecoveryProfile.None => "none",
            RecoveryProfile.Aggressive => "aggressive",
            _ => throw new ArgumentOutOfRangeException(nameof(recoveryProfile), recoveryProfile, "알 수 없는 만회 프로필입니다."),
        };
    }

    private void ProcessPassengerPhaseTransitions(FlightRotationState state)
    {
        if (state.PassengerCount <= 0 || !state.TurnaroundStartedAt.HasValue || !state.PassengerPhase.HasValue)
        {
            return;
        }

        var keepProcessing = true;
        while (keepProcessing)
        {
            keepProcessing = false;

            if (state.PassengerPhase == PassengerPhase.Deplaning &&
                (!IsRemoteStand(state)
                    ? _clock.CurrentTime >= GetDeplaningCompletedTime(state)
                    : state.DeplaningBusCompletedAt.HasValue && _clock.CurrentTime >= state.DeplaningBusCompletedAt.Value))
            {
                EnterPassengerPhase(state, PassengerPhase.Turnaround);
                keepProcessing = true;
                continue;
            }

            if (state.PassengerPhase == PassengerPhase.Turnaround &&
                _clock.CurrentTime >= GetBoardingStartTime(state))
            {
                EnterPassengerPhase(state, PassengerPhase.Boarding);
                if (IsRemoteStand(state))
                {
                    EnsureBusTripsQueued(state, BusServiceStage.Boarding);
                }

                keepProcessing = true;
            }
        }
    }

    private void EnsureOnboardWaitTracking(FlightRotationState state, TimeSpan startedAt)
    {
        if (state.PassengerCount <= 0 || state.PassengerPhase != PassengerPhase.OnboardArrival)
        {
            return;
        }

        state.PassengerWaitStartedAt ??= startedAt;
        EmitGateHoldReminderIfDue(state);
    }

    private void CompleteOnboardWaiting(FlightRotationState state, TimeSpan endedAt)
    {
        if (!state.PassengerWaitStartedAt.HasValue)
        {
            return;
        }

        state.AccumulatedOnboardWaitMinutes += Math.Max(0, (int)Math.Ceiling((endedAt - state.PassengerWaitStartedAt.Value).TotalMinutes));
        state.PassengerWaitStartedAt = null;
        state.GateHoldReminderCount = 0;
    }

    private int GetCurrentOnboardWaitMinutes(FlightRotationState state)
    {
        var totalMinutes = state.AccumulatedOnboardWaitMinutes;
        if (state.PassengerWaitStartedAt.HasValue)
        {
            totalMinutes += Math.Max(0, (int)Math.Ceiling((_clock.CurrentTime - state.PassengerWaitStartedAt.Value).TotalMinutes));
        }

        return totalMinutes;
    }

    private void EmitGateHoldReminderIfDue(FlightRotationState state)
    {
        if (!state.PassengerWaitStartedAt.HasValue ||
            state.Phase != FlightPhase.Landed ||
            !string.IsNullOrWhiteSpace(state.CurrentStandId))
        {
            return;
        }

        var waitMinutes = GetCurrentOnboardWaitMinutes(state);
        var dueReminderCount = waitMinutes / 30;
        while (state.GateHoldReminderCount < dueReminderCount)
        {
            state.GateHoldReminderCount++;
            EmitEvent("GateHoldReminder", new[]
            {
                SimEventField.FromString("level", "WARN"),
                SimEventField.FromString("flight", state.Plan.ArrivalFlightNumber),
                SimEventField.FromString("departureFlight", state.Plan.DepartureFlightNumber),
                SimEventField.FromString("aircraft", state.Plan.AircraftId),
                SimEventField.FromString("reason", state.StandOverlapHoldActive ? "StandOverlapMaterialized" : "NoGateAvailable"),
                SimEventField.FromNumber("waitMinutes", state.GateHoldReminderCount * 30),
            });
        }
    }

    private static int GetTerminalPassengerCount(FlightRotationState state)
    {
        if (state.PassengerCount <= 0 || !state.PassengerPhase.HasValue)
        {
            return 0;
        }

        return state.PassengerPhase.Value is PassengerPhase.Turnaround or PassengerPhase.Boarding
            ? state.PassengerCount
            : 0;
    }

    private static bool IsBusQueueWaiting(FlightRotationState state)
    {
        if (!state.PassengerPhase.HasValue)
        {
            return false;
        }

        return state.PassengerPhase.Value switch
        {
            PassengerPhase.Deplaning => state.DeplaningBusTripsQueued && !state.DeplaningBusCompletedAt.HasValue,
            PassengerPhase.Boarding => state.BoardingBusTripsQueued && !state.BoardingBusCompletedAt.HasValue,
            _ => false,
        };
    }

    private TimeSpan GetDeplaningCompletedTime(FlightRotationState state)
    {
        var turnaroundStartedAt = state.TurnaroundStartedAt ?? state.ActualArrivalTime;
        var deplaningDuration = TimeSpan.FromMinutes(Math.Clamp((int)Math.Ceiling(state.PassengerCount / 40.0d), 4, 12));
        return turnaroundStartedAt + deplaningDuration;
    }

    private TimeSpan GetBoardingStartTime(FlightRotationState state)
    {
        var boardingDuration = TimeSpan.FromMinutes(Math.Clamp((int)Math.Ceiling(state.PassengerCount / 35.0d), 6, 15));
        var plannedBoardingStart = state.ReadyForDepartureTime - boardingDuration;
        var deplaningCompletedAt = GetDeplaningCompletedTime(state);
        return plannedBoardingStart > deplaningCompletedAt
            ? plannedBoardingStart
            : deplaningCompletedAt;
    }

    private TimeSpan GetOperationalReadyForDepartureTime(FlightRotationState state)
    {
        if (!IsRemoteStand(state) || !state.BoardingBusTripsQueued)
        {
            return state.ReadyForDepartureTime;
        }

        if (!state.BoardingBusCompletedAt.HasValue)
        {
            return GetExpectedReadyForDepartureTime(state);
        }

        return state.BoardingBusCompletedAt.Value > state.ReadyForDepartureTime
            ? state.BoardingBusCompletedAt.Value
            : state.ReadyForDepartureTime;
    }

    private TimeSpan GetExpectedReadyForDepartureTime(FlightRotationState state)
    {
        if (!IsRemoteStand(state))
        {
            return state.ReadyForDepartureTime;
        }

        if (state.BoardingBusCompletedAt.HasValue)
        {
            return state.BoardingBusCompletedAt.Value > state.ReadyForDepartureTime
                ? state.BoardingBusCompletedAt.Value
                : state.ReadyForDepartureTime;
        }

        if (state.BoardingBusTripsQueued &&
            TryEstimateBusStageCompletionTime(state, BusServiceStage.Boarding, out var estimatedBoardingCompletedAt))
        {
            return estimatedBoardingCompletedAt > state.ReadyForDepartureTime
                ? estimatedBoardingCompletedAt
                : state.ReadyForDepartureTime;
        }

        return state.ReadyForDepartureTime;
    }

    private bool TryEstimateBusStageCompletionTime(FlightRotationState state, BusServiceStage stage, out TimeSpan completedAt)
    {
        completedAt = TimeSpan.Zero;
        if (!HasBusFleetModel || _scenario.BusFleet is null || _scenario.BusFleet.Count <= 0)
        {
            return false;
        }

        var requiredTrips = stage == BusServiceStage.Deplaning
            ? state.RequiredDeplaningBusTrips
            : state.RequiredBoardingBusTrips;
        var completedTrips = stage == BusServiceStage.Deplaning
            ? state.CompletedDeplaningBusTrips
            : state.CompletedBoardingBusTrips;
        if (requiredTrips <= 0 || completedTrips >= requiredTrips)
        {
            completedAt = _clock.CurrentTime;
            return true;
        }

        var activeTrips = _activeBusTrips
            .Select(trip => new ActiveBusTrip(trip.Ticket, trip.ReturnAt))
            .OrderBy(trip => trip.ReturnAt)
            .ToList();
        var queuedTrips = new Queue<BusTripTicket>(_busQueue);
        var cursor = _clock.CurrentTime;

        while (completedTrips < requiredTrips)
        {
            while (activeTrips.Count < _scenario.BusFleet.Count && queuedTrips.Count > 0)
            {
                activeTrips.Add(new ActiveBusTrip(queuedTrips.Dequeue(), cursor + TimeSpan.FromMinutes(_scenario.BusFleet.RoundTripMinutes)));
            }

            if (activeTrips.Count == 0)
            {
                return false;
            }

            var nextReturnAt = activeTrips.Min(trip => trip.ReturnAt);
            cursor = nextReturnAt;
            var returnedTrips = activeTrips.Where(trip => trip.ReturnAt == nextReturnAt).ToArray();
            foreach (var returnedTrip in returnedTrips)
            {
                activeTrips.Remove(returnedTrip);
                if (IsBusTripForState(returnedTrip.Ticket, state, stage))
                {
                    completedTrips++;
                    completedAt = cursor;
                    if (completedTrips >= requiredTrips)
                    {
                        return true;
                    }
                }
            }
        }

        return completedAt > TimeSpan.Zero;
    }

    private static bool IsBusTripForState(BusTripTicket ticket, FlightRotationState state, BusServiceStage stage)
    {
        return ticket.Stage == stage &&
               string.Equals(ticket.RotationId, state.Plan.RotationId, StringComparison.OrdinalIgnoreCase);
    }

    private void EnsureBusTripsQueued(FlightRotationState state, BusServiceStage stage)
    {
        if (!HasBusFleetModel || !IsRemoteStand(state))
        {
            return;
        }

        var requiredTrips = GetRequiredBusTrips(state);
        if (requiredTrips <= 0)
        {
            return;
        }

        if (stage == BusServiceStage.Deplaning)
        {
            if (state.DeplaningBusTripsQueued)
            {
                return;
            }

            state.DeplaningBusTripsQueued = true;
            state.RequiredDeplaningBusTrips = requiredTrips;
        }
        else
        {
            if (state.BoardingBusTripsQueued)
            {
                return;
            }

            state.BoardingBusTripsQueued = true;
            state.RequiredBoardingBusTrips = requiredTrips;
        }

        var flightNumber = stage == BusServiceStage.Deplaning
            ? state.Plan.ArrivalFlightNumber
            : state.Plan.DepartureFlightNumber;
        var standId = state.CurrentStandId ?? state.PreferredStandId ?? "UNKNOWN";
        var firstQueuePosition = _busQueue.Count + 1;

        for (var tripIndex = 1; tripIndex <= requiredTrips; tripIndex++)
        {
            _busQueue.Enqueue(new BusTripTicket(
                state.Plan.RotationId,
                flightNumber,
                standId,
                stage,
                tripIndex));
        }

        EmitBusQueueChanged();
        DispatchQueuedBusTrips();

        if (_busQueue.Count > 0)
        {
            EmitBusHold(state, stage, firstQueuePosition);
        }
    }

    private void EmitBusHold(FlightRotationState state, BusServiceStage stage, int queuePosition)
    {
        var type = stage == BusServiceStage.Deplaning ? "TaxiHold" : "BoardingHold";
        var flight = stage == BusServiceStage.Deplaning
            ? state.Plan.ArrivalFlightNumber
            : state.Plan.DepartureFlightNumber;

        EmitEvent(type, new[]
        {
            SimEventField.FromString("flight", flight),
            SimEventField.FromString("aircraft", state.Plan.AircraftId),
            SimEventField.FromString("reason", "BusQueue"),
            SimEventField.FromNumber("queuePosition", queuePosition),
        });
    }

    private int GetRequiredBusTrips(FlightRotationState state)
    {
        if (string.IsNullOrWhiteSpace(state.Plan.AircraftTypeId) ||
            !_aircraftTypesById.TryGetValue(state.Plan.AircraftTypeId, out var aircraftType))
        {
            return 0;
        }

        return aircraftType.SizeClass == AircraftSizeClass.Wide ? 6 : 2;
    }

    private bool IsRemoteStand(FlightRotationState state)
    {
        return string.Equals(GetAssignedStandType(state), "remote", StringComparison.OrdinalIgnoreCase);
    }

    private void EnterPassengerPhase(FlightRotationState state, PassengerPhase phase)
    {
        if (state.PassengerCount <= 0 || state.PassengerPhase == phase)
        {
            return;
        }

        state.PassengerPhase = phase;
        EmitEvent("PassengerPhaseChanged", new[]
        {
            SimEventField.FromString("flight", phase == PassengerPhase.Boarding || phase == PassengerPhase.Departed
                ? state.Plan.DepartureFlightNumber
                : state.Plan.ArrivalFlightNumber),
            SimEventField.FromString("arrivalFlight", state.Plan.ArrivalFlightNumber),
            SimEventField.FromString("departureFlight", state.Plan.DepartureFlightNumber),
            SimEventField.FromString("aircraft", state.Plan.AircraftId),
            SimEventField.FromString("phase", FormatPassengerPhase(phase)),
            SimEventField.FromNumber("passengers", state.PassengerCount),
        });
    }

    private void EmitPendingSatisfactionEvents()
    {
        foreach (var state in _rotationStates)
        {
            EmitSatisfactionChanged(state);
        }
    }

    private void EmitSatisfactionChanged(FlightRotationState state)
    {
        if (state.PassengerCount <= 0 || state.SatisfactionEmitted)
        {
            return;
        }

        var departureSlot = _slotTable.GetAssignedSlot(state.Plan.DepartureFlightNumber);
        var departureDelayMinutes = departureSlot.HasValue
            ? CalculateDepartureDelayMinutes(GetOperationalReadyForDepartureTime(state), departureSlot)
            : 0;
        var onboardWaitMinutes = GetCurrentOnboardWaitMinutes(state);
        var delayPenalty = CalculateDelaySatisfactionPenalty(departureDelayMinutes);
        var onboardWaitPenalty = CalculateOnboardWaitSatisfactionPenalty(onboardWaitMinutes);
        var remotePenalty = GetRemoteStandSatisfactionPenalty(state);
        var score = CalculateSatisfactionScore(delayPenalty, onboardWaitPenalty, remotePenalty);

        state.SatisfactionEmitted = true;
        EmitEvent("SatisfactionChanged", new[]
        {
            SimEventField.FromString("flight", state.Plan.DepartureFlightNumber),
            SimEventField.FromString("arrivalFlight", state.Plan.ArrivalFlightNumber),
            SimEventField.FromString("departureFlight", state.Plan.DepartureFlightNumber),
            SimEventField.FromString("aircraft", state.Plan.AircraftId),
            SimEventField.FromNumber("passengers", state.PassengerCount),
            SimEventField.FromNumber("score", score),
            SimEventField.FromNumber("delayMin", departureDelayMinutes),
            SimEventField.FromNumber("delayPenalty", delayPenalty),
            SimEventField.FromNumber("onboardWaitMin", onboardWaitMinutes),
            SimEventField.FromNumber("onboardWaitPenalty", onboardWaitPenalty),
            SimEventField.FromNumber("remotePenalty", remotePenalty),
            SimEventField.FromString("standType", GetAssignedStandType(state)),
        });
    }

    private int GetRemoteStandSatisfactionPenalty(FlightRotationState state)
    {
        return string.Equals(GetAssignedStandType(state), "remote", StringComparison.OrdinalIgnoreCase)
            ? RemoteStandPenaltyScore
            : 0;
    }

    private string GetAssignedStandType(FlightRotationState state)
    {
        var standType = GetAssignedStandTypeValue(state);
        return standType.HasValue ? FormatStandType(standType.Value) : "none";
    }

    private string? GetAssignedStandId(FlightRotationState state)
    {
        return !string.IsNullOrWhiteSpace(state.CurrentStandId)
            ? state.CurrentStandId
            : state.PreferredStandId;
    }

    private string GetAircraftSizeClass(FlightRotationState state)
    {
        return !string.IsNullOrWhiteSpace(state.Plan.AircraftTypeId) &&
               _aircraftTypesById.TryGetValue(state.Plan.AircraftTypeId, out var aircraftType)
            ? aircraftType.SizeClass.ToString()
            : string.Empty;
    }

    private StandType? GetAssignedStandTypeValue(FlightRotationState state)
    {
        if (state.CurrentStandType.HasValue)
        {
            return state.CurrentStandType.Value;
        }

        if (!string.IsNullOrWhiteSpace(state.PreferredStandId) &&
            _standsById.TryGetValue(state.PreferredStandId, out var stand))
        {
            return stand.Type;
        }

        return null;
    }

    private static int CalculateDelaySatisfactionPenalty(int departureDelayMinutes)
    {
        return Math.Max(0, (int)Math.Ceiling(departureDelayMinutes / 5.0d));
    }

    private static int CalculateOnboardWaitSatisfactionPenalty(int onboardWaitMinutes)
    {
        return Math.Max(0, (int)Math.Ceiling(onboardWaitMinutes / 3.0d));
    }

    private static int CalculateSatisfactionScore(int delayPenalty, int onboardWaitPenalty, int remotePenalty)
    {
        return Math.Max(0, MaximumSatisfactionScore - delayPenalty - onboardWaitPenalty - remotePenalty);
    }

    private static string FormatPassengerPhase(PassengerPhase phase)
    {
        return phase switch
        {
            PassengerPhase.OnboardArrival => "onboard-arrival",
            PassengerPhase.Deplaning => "deplaning",
            PassengerPhase.Turnaround => "turnaround",
            PassengerPhase.Boarding => "boarding",
            PassengerPhase.Departed => "departed",
            _ => throw new ArgumentOutOfRangeException(nameof(phase), phase, "알 수 없는 승객 단계입니다."),
        };
    }

    private static string FormatBusServiceStage(BusServiceStage stage)
    {
        return stage switch
        {
            BusServiceStage.Deplaning => "deplaning",
            BusServiceStage.Boarding => "boarding",
            _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, "알 수 없는 버스 서비스 단계입니다."),
        };
    }

    private enum BusServiceStage
    {
        Deplaning,
        Boarding,
    }

    private sealed class BusTripTicket
    {
        public BusTripTicket(string rotationId, string flightNumber, string standId, BusServiceStage stage, int tripIndex)
        {
            RotationId = rotationId;
            FlightNumber = flightNumber;
            StandId = standId;
            Stage = stage;
            TripIndex = tripIndex;
        }

        public string RotationId { get; }

        public string FlightNumber { get; }

        public string StandId { get; }

        public BusServiceStage Stage { get; }

        public int TripIndex { get; }
    }

    private sealed class ActiveBusTrip
    {
        public ActiveBusTrip(BusTripTicket ticket, TimeSpan returnAt)
        {
            Ticket = ticket;
            ReturnAt = returnAt;
        }

        public BusTripTicket Ticket { get; }

        public TimeSpan ReturnAt { get; }
    }

    private sealed class SlotMove
    {
        public SlotMove(string flightNumber, TimeSpan slotTime)
        {
            FlightNumber = flightNumber;
            SlotTime = slotTime;
        }

        public string FlightNumber { get; }

        public TimeSpan SlotTime { get; }
    }

    private sealed class FlightImpact
    {
        public FlightImpact(TimeSpan actualTime, int predictedDelayMinutes)
        {
            ActualTime = actualTime;
            PredictedDelayMinutes = predictedDelayMinutes;
        }

        public TimeSpan ActualTime { get; }

        public int PredictedDelayMinutes { get; }

        public int ActualDeltaMinutes(FlightImpact original)
        {
            return (int)Math.Ceiling((ActualTime - original.ActualTime).TotalMinutes);
        }
    }

    private sealed class DeepReassignmentEvaluation
    {
        public DeepReassignmentEvaluation(
            bool canApply,
            string? rejectionReason,
            IReadOnlyList<ReassignAffectedFlight> affectedFlights,
            IReadOnlyDictionary<string, TimeSpan> originalSlotTimesByFlight,
            IReadOnlyDictionary<string, TimeSpan> finalSlotTimesByFlight,
            IReadOnlyDictionary<string, int> finalArrivalDelaysByFlight)
        {
            CanApply = canApply;
            RejectionReason = rejectionReason;
            AffectedFlights = affectedFlights;
            OriginalSlotTimesByFlight = originalSlotTimesByFlight;
            FinalSlotTimesByFlight = finalSlotTimesByFlight;
            FinalArrivalDelaysByFlight = finalArrivalDelaysByFlight;
        }

        public bool CanApply { get; }

        public string? RejectionReason { get; }

        public IReadOnlyList<ReassignAffectedFlight> AffectedFlights { get; }

        public IReadOnlyDictionary<string, TimeSpan> OriginalSlotTimesByFlight { get; }

        public IReadOnlyDictionary<string, TimeSpan> FinalSlotTimesByFlight { get; }

        public IReadOnlyDictionary<string, int> FinalArrivalDelaysByFlight { get; }

        public DeepReassignmentEvaluation WithRejection(string rejectionReason)
        {
            return new DeepReassignmentEvaluation(false, rejectionReason, AffectedFlights, OriginalSlotTimesByFlight, FinalSlotTimesByFlight, FinalArrivalDelaysByFlight);
        }

        public static DeepReassignmentEvaluation Rejected(string rejectionReason, IReadOnlyList<ReassignAffectedFlight> affectedFlights)
        {
            return new DeepReassignmentEvaluation(
                false,
                rejectionReason,
                affectedFlights,
                new Dictionary<string, TimeSpan>(StringComparer.OrdinalIgnoreCase),
                new Dictionary<string, TimeSpan>(StringComparer.OrdinalIgnoreCase),
                new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase));
        }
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

    private readonly struct StandPlanWindow
    {
        public StandPlanWindow(TimeSpan start, TimeSpan end)
        {
            Start = start;
            End = end;
        }

        public TimeSpan Start { get; }

        public TimeSpan End { get; }

        public bool Overlaps(StandPlanWindow other)
        {
            return Start < other.End && other.Start < End;
        }
    }
}
