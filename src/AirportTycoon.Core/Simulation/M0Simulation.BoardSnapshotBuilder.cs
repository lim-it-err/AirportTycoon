namespace AirportTycoon.Core.Simulation;

public sealed partial class M0Simulation
{
    private sealed class BoardSnapshotBuilder
    {
        private readonly M0Simulation _simulation;

        public BoardSnapshotBuilder(M0Simulation simulation)
        {
            _simulation = simulation;
        }

        public BoardSnapshot Build()
        {
            var flights = new List<BoardFlightSnapshot>(_simulation._rotationStates.Count * 2);
            var stands = new List<BoardStandSnapshot>(_simulation._scenario.Stands.Count);
            var standAllocations = new List<BoardStandAllocationSnapshot>(_simulation._rotationStates.Count);
            var waitingFlights = new List<BoardWaitingFlightSnapshot>();

            foreach (var state in _simulation._rotationStates)
            {
                flights.Add(BuildArrivalSnapshot(state));
                flights.Add(BuildDepartureSnapshot(state));
                AddWaitingFlight(waitingFlights, state);
                AddStandAllocation(standAllocations, state);
            }

            foreach (var stand in _simulation._scenario.Stands)
            {
                AddStandSnapshot(stands, stand);
            }

            return new BoardSnapshot(
                _simulation._scenario.ScenarioId,
                _simulation._scenario.RunwayId,
                _simulation._scenario.StartTime,
                _simulation._scenario.EndTime,
                _simulation._clock.CurrentTime,
                flights.OrderBy(flight => flight.SlotTime).ThenBy(flight => flight.OperationType),
                stands,
                standAllocations.OrderBy(allocation => allocation.StandId, StringComparer.OrdinalIgnoreCase).ThenBy(allocation => allocation.OccupiedFromTime),
                waitingFlights,
                BuildBusFleetSnapshot(),
                _simulation._scenario.CurfewTime,
                _simulation._scenario.Runways);
        }

        private void AddWaitingFlight(List<BoardWaitingFlightSnapshot> waitingFlights, FlightRotationState state)
        {
            if (state.Phase != FlightPhase.Landed || !string.IsNullOrWhiteSpace(state.CurrentStandId))
            {
                return;
            }

            waitingFlights.Add(new BoardWaitingFlightSnapshot(
                state.Plan.RotationId,
                state.Plan.ArrivalFlightNumber,
                state.Plan.DepartureFlightNumber,
                state.Plan.AircraftId,
                "게이트 대기",
                state.PassengerCount,
                _simulation.GetCurrentOnboardWaitMinutes(state)));
        }

        private void AddStandAllocation(List<BoardStandAllocationSnapshot> standAllocations, FlightRotationState state)
        {
            var standId = state.CurrentStandId ?? state.PreferredStandId;
            if (string.IsNullOrWhiteSpace(standId) ||
                !_simulation._standsById.TryGetValue(standId, out var allocationStand))
            {
                return;
            }

            var occupiedFrom = _simulation.GetDisplayedStandStartTime(state);
            var occupiedUntil = _simulation.GetDisplayedStandEndTime(state, _simulation.GetStandPenaltyMinutes(state, allocationStand));
            var totalMinutes = Math.Max(1.0, (occupiedUntil - occupiedFrom).TotalMinutes);
            var progress = _simulation.HasStandOccupancyStarted(state)
                ? Math.Clamp((float)((_simulation._clock.CurrentTime - occupiedFrom).TotalMinutes / totalMinutes), 0.0f, 1.0f)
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
                _simulation.GetStandPenaltyMinutes(state, allocationStand),
                _simulation.HasStandOccupancyStarted(state),
                state.PassengerCount,
                GetTerminalPassengerCount(state),
                state.PassengerPhase,
                IsBusQueueWaiting(state),
                _simulation.HasStandOverlapForecast(state)));
        }

        private void AddStandSnapshot(List<BoardStandSnapshot> stands, StandDefinition stand)
        {
            var occupiedState = _simulation._rotationStates.FirstOrDefault(state => string.Equals(state.CurrentStandId, stand.StandId, StringComparison.OrdinalIgnoreCase));
            if (occupiedState is null)
            {
                stands.Add(new BoardStandSnapshot(stand.StandId, stand.Type, null, null, null, null, null, null, 0.0f, 0, 0, null, false));
                return;
            }

            var occupiedFrom = _simulation.GetDisplayedStandStartTime(occupiedState);
            var occupiedUntil = _simulation.GetAssignedSlot(occupiedState, occupiedState.Plan.DepartureFlightNumber) ?? _simulation.GetOperationalReadyForDepartureTime(occupiedState);
            var total = Math.Max(1.0, (occupiedUntil - occupiedFrom).TotalMinutes);
            var progress = Math.Clamp((float)((_simulation._clock.CurrentTime - occupiedFrom).TotalMinutes / total), 0.0f, 1.0f);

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
                _simulation.HasStandOverlapForecast(occupiedState)));
        }

        private BoardFlightSnapshot BuildArrivalSnapshot(FlightRotationState state)
        {
            var delayMinutes = state.CurrentArrivalDelayMinutes;
            var visualStatus = state.Phase == FlightPhase.Scheduled
                ? GetDelayVisualStatus(delayMinutes)
                : state.Phase == FlightPhase.Diverted ? BoardFlightVisualStatus.Cancelled : BoardFlightVisualStatus.Done;
            var onboardWaitMinutes = _simulation.GetCurrentOnboardWaitMinutes(state);
            var departureDelayMinutes = CalculateDepartureDelayMinutes(_simulation.GetOperationalReadyForDepartureTime(state), _simulation.GetAssignedSlot(state, state.Plan.DepartureFlightNumber));
            var delayPenalty = CalculateDelaySatisfactionPenalty(departureDelayMinutes);
            var onboardWaitPenalty = CalculateOnboardWaitSatisfactionPenalty(onboardWaitMinutes);
            var remotePenalty = _simulation.GetRemoteStandSatisfactionPenalty(state);
            var satisfactionScore = CalculateSatisfactionScore(delayPenalty, onboardWaitPenalty, remotePenalty);

            var statusText = state.Phase switch
            {
                FlightPhase.Scheduled when delayMinutes > 0 => $"지연 +{delayMinutes}m",
                FlightPhase.Diverted => "결항",
                FlightPhase.Landed when _simulation.HasStandModel && string.IsNullOrWhiteSpace(state.CurrentStandId) => "게이트 대기",
                FlightPhase.Scheduled => BuildInboundStatusText(state),
                _ => "도착 완료",
            };

            return new BoardFlightSnapshot(
                state.Plan.RotationId,
                state.Plan.AircraftId,
                state.Plan.ArrivalFlightNumber,
                state.Plan.DepartureFlightNumber,
                _simulation.GetArrivalRunwayId(state),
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
                _simulation.GetAssignedStandId(state),
                _simulation.GetAssignedStandTypeValue(state),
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
            var departureSlot = _simulation.GetAssignedSlot(state, state.Plan.DepartureFlightNumber);
            var delayMinutes = CalculateDepartureDelayMinutes(_simulation.GetOperationalReadyForDepartureTime(state), departureSlot);
            var waitingReason = GetWaitingReason(state, departureSlot);
            var expectedWaitMinutes = GetExpectedWaitMinutes(state, departureSlot, waitingReason);
            var visualStatus = GetDepartureVisualStatus(state, departureSlot, delayMinutes, waitingReason);
            var onboardWaitMinutes = _simulation.GetCurrentOnboardWaitMinutes(state);
            var delayPenalty = CalculateDelaySatisfactionPenalty(delayMinutes);
            var onboardWaitPenalty = CalculateOnboardWaitSatisfactionPenalty(onboardWaitMinutes);
            var remotePenalty = _simulation.GetRemoteStandSatisfactionPenalty(state);
            var satisfactionScore = CalculateSatisfactionScore(delayPenalty, onboardWaitPenalty, remotePenalty);

            return new BoardFlightSnapshot(
                state.Plan.RotationId,
                state.Plan.AircraftId,
                state.Plan.DepartureFlightNumber,
                state.Plan.ArrivalFlightNumber,
                _simulation.GetDepartureRunwayId(state),
                RunwayOperationType.Departure,
                departureSlot ?? state.Plan.DepartureSlotTime ?? _simulation.GetOperationalReadyForDepartureTime(state),
                state.Phase,
                visualStatus,
                delayMinutes,
                state.Phase == FlightPhase.Departed,
                GetDepartureStatusText(state, waitingReason, delayMinutes),
                waitingReason,
                expectedWaitMinutes,
                state.PassengerCount,
                state.PassengerPhase,
                _simulation.GetAssignedStandId(state),
                _simulation.GetAssignedStandTypeValue(state),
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

            if (_simulation.GetOperationalReadyForDepartureTime(state) > departureSlot.Value)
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

            var expectedReadyAt = _simulation.GetExpectedReadyForDepartureTime(state);
            return Math.Max(0, (int)Math.Ceiling((expectedReadyAt - _simulation._clock.CurrentTime).TotalMinutes));
        }

        private BoardBusFleetSnapshot? BuildBusFleetSnapshot()
        {
            if (!_simulation.HasBusFleetModel || _simulation._scenario.BusFleet is null)
            {
                return null;
            }

            return new BoardBusFleetSnapshot(
                _simulation._scenario.BusFleet.Count,
                _simulation._activeBusTrips.Count,
                _simulation._scenario.BusFleet.Count - _simulation._activeBusTrips.Count,
                _simulation._busQueue.Count);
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
    }
}
