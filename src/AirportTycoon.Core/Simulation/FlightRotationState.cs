namespace AirportTycoon.Core.Simulation;

internal sealed class FlightRotationState
{
    public FlightRotationState(FlightRotationPlan plan, int resolvedArrivalDelayMinutes, int passengerCount)
    {
        Plan = plan ?? throw new ArgumentNullException(nameof(plan));
        CurrentArrivalDelayMinutes = resolvedArrivalDelayMinutes;
        AssignedArrivalSlotTime = plan.ArrivalSlotTime;
        PassengerCount = passengerCount;
        Phase = FlightPhase.Scheduled;
        InboundStatus = InboundFlightStatus.Scheduled;
    }

    public FlightRotationPlan Plan { get; }

    public FlightPhase Phase { get; set; }

    public int CurrentArrivalDelayMinutes { get; set; }

    public TimeSpan AssignedArrivalSlotTime { get; set; }

    public InboundFlightStatus InboundStatus { get; set; }

    public bool TurnaroundWarningEmitted { get; set; }

    public bool MissingDepartureSlotHoldEmitted { get; set; }

    public bool LateInboundInjected { get; set; }

    public bool RecoveryApplied { get; set; }

    public bool FuelWarningEmitted { get; set; }

    public bool FuelEmergencyDeclared { get; set; }

    public bool CurfewViolationEmitted { get; set; }

    public bool NoGateAvailableHoldEmitted { get; set; }

    public bool StandOverlapHoldActive { get; set; }

    public bool StandOverlapMaterializedEmitted { get; set; }

    public TimeSpan? StandOverlapHoldStartedAt { get; set; }

    public string? StandOverlapHoldStandId { get; set; }

    public int PassengerCount { get; }

    public PassengerPhase? PassengerPhase { get; set; }

    public TimeSpan? PassengerWaitStartedAt { get; set; }

    public int AccumulatedOnboardWaitMinutes { get; set; }

    public int GateHoldReminderCount { get; set; }

    public bool SatisfactionEmitted { get; set; }

    public int RequiredDeplaningBusTrips { get; set; }

    public int CompletedDeplaningBusTrips { get; set; }

    public bool DeplaningBusTripsQueued { get; set; }

    public TimeSpan? DeplaningBusCompletedAt { get; set; }

    public int RequiredBoardingBusTrips { get; set; }

    public int CompletedBoardingBusTrips { get; set; }

    public bool BoardingBusTripsQueued { get; set; }

    public TimeSpan? BoardingBusCompletedAt { get; set; }

    public string? PreferredStandId { get; set; }

    public string? CurrentStandId { get; set; }

    public StandType? CurrentStandType { get; set; }

    public int CurrentStandPenaltyMinutes { get; set; }

    public TimeSpan? TurnaroundStartedAt { get; set; }

    public TimeSpan? StandAssignedAt { get; set; }

    public TimeSpan? StandOccupancyStartedAt { get; set; }

    public TimeSpan ActualArrivalTime => AssignedArrivalSlotTime + TimeSpan.FromMinutes(CurrentArrivalDelayMinutes);

    public int EffectiveTurnaroundMinutes => Plan.MinimumTurnaroundMinutes + CurrentStandPenaltyMinutes;

    public TimeSpan ReadyForDepartureTime => (TurnaroundStartedAt ?? ActualArrivalTime) + TimeSpan.FromMinutes(EffectiveTurnaroundMinutes);
}
