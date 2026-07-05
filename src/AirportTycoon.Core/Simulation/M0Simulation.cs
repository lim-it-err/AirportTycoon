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
    private bool _sessionStarted;
    private bool _sessionFinished;

    public M0Simulation(ISimClock clock, IRng rng, AirportScenario scenario, ISimEventSink eventSink, IReplayCommandSink? replayCommandSink = null)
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
        _slotTable = new RunwaySlotTable(scenario.RunwayId, eventSink);
        _rotationStates = scenario.Rotations
            .Select(plan => new FlightRotationState(plan, ResolveArrivalDelayMinutes(plan, random)))
            .OrderBy(state => state.Plan.ArrivalSlotTime)
            .ToList();

        InitializeSlotAssignments();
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

    public BoardSnapshot GetBoardSnapshot()
    {
        var flights = new List<BoardFlightSnapshot>(_rotationStates.Count * 2);
        foreach (var state in _rotationStates)
        {
            flights.Add(BuildArrivalSnapshot(state));
            flights.Add(BuildDepartureSnapshot(state));
        }

        return new BoardSnapshot(
            _scenario.ScenarioId,
            _scenario.RunwayId,
            _scenario.StartTime,
            _scenario.EndTime,
            _clock.CurrentTime,
            flights.OrderBy(flight => flight.SlotTime).ThenBy(flight => flight.OperationType));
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

                        state.Phase = FlightPhase.TurnAround;
                        EmitEvent("TurnAroundStarted", new[]
                        {
                            SimEventField.FromString("arrivalFlight", state.Plan.ArrivalFlightNumber),
                            SimEventField.FromString("departureFlight", state.Plan.DepartureFlightNumber),
                            SimEventField.FromString("aircraft", state.Plan.AircraftId),
                            SimEventField.FromNumber("minimumTurnaroundMin", state.Plan.MinimumTurnaroundMinutes),
                        });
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
                    }
                    break;
            }
        }
    }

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
            var predictedReady = newSlotTime + TimeSpan.FromMinutes(state.CurrentArrivalDelayMinutes + state.Plan.MinimumTurnaroundMinutes);
            var departureSlot = _slotTable.GetAssignedSlot(state.Plan.DepartureFlightNumber);
            if (departureSlot.HasValue && departureSlot.Value < predictedReady)
            {
                return new ReassignmentEvaluation(false, "기체 연결 턴어라운드 최소 시간 위반입니다.", affectedFlights);
            }
        }
        else
        {
            if (newSlotTime < state.ReadyForDepartureTime)
            {
                return new ReassignmentEvaluation(false, "기체 연결 턴어라운드 최소 시간 위반입니다.", affectedFlights);
            }
        }

        return new ReassignmentEvaluation(true, null, affectedFlights);
    }

    private IReadOnlyList<ReassignAffectedFlight> BuildAffectedFlights(FlightRotationState state, string flightNumber, TimeSpan newSlotTime)
    {
        var currentArrivalDelay = state.CurrentArrivalDelayMinutes;
        var currentDepartureSlot = _slotTable.GetAssignedSlot(state.Plan.DepartureFlightNumber);
        var currentDepartureDelay = CalculateDepartureDelayMinutes(state.ReadyForDepartureTime, currentDepartureSlot);

        TimeSpan previewArrivalSlot = state.AssignedArrivalSlotTime;
        TimeSpan? previewDepartureSlot = currentDepartureSlot;

        if (IsArrivalFlight(state, flightNumber))
        {
            previewArrivalSlot = newSlotTime;
        }
        else
        {
            previewDepartureSlot = newSlotTime;
        }

        var previewReady = previewArrivalSlot + TimeSpan.FromMinutes(state.CurrentArrivalDelayMinutes + state.Plan.MinimumTurnaroundMinutes);
        var previewDepartureDelay = CalculateDepartureDelayMinutes(previewReady, previewDepartureSlot);
        var arrivalSlotDeltaMinutes = (int)(previewArrivalSlot - state.AssignedArrivalSlotTime).TotalMinutes;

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
            waitingReason: null,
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
        });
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
}
