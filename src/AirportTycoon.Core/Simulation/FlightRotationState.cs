namespace AirportTycoon.Core.Simulation;

internal sealed class FlightRotationState
{
    public FlightRotationState(FlightRotationPlan plan, int resolvedArrivalDelayMinutes)
    {
        Plan = plan ?? throw new ArgumentNullException(nameof(plan));
        CurrentArrivalDelayMinutes = resolvedArrivalDelayMinutes;
        AssignedArrivalSlotTime = plan.ArrivalSlotTime;
        Phase = FlightPhase.Scheduled;
    }

    public FlightRotationPlan Plan { get; }

    public FlightPhase Phase { get; set; }

    public int CurrentArrivalDelayMinutes { get; set; }

    public TimeSpan AssignedArrivalSlotTime { get; set; }

    public bool TurnaroundWarningEmitted { get; set; }

    public bool MissingDepartureSlotHoldEmitted { get; set; }

    public bool LateInboundInjected { get; set; }

    public bool NoGateAvailableHoldEmitted { get; set; }

    public string? PreferredStandId { get; set; }

    public string? CurrentStandId { get; set; }

    public StandType? CurrentStandType { get; set; }

    public int CurrentStandPenaltyMinutes { get; set; }

    public TimeSpan? TurnaroundStartedAt { get; set; }

    public TimeSpan? StandAssignedAt { get; set; }

    public TimeSpan ActualArrivalTime => AssignedArrivalSlotTime + TimeSpan.FromMinutes(CurrentArrivalDelayMinutes);

    public int EffectiveTurnaroundMinutes => Plan.MinimumTurnaroundMinutes + CurrentStandPenaltyMinutes;

    public TimeSpan ReadyForDepartureTime => (TurnaroundStartedAt ?? ActualArrivalTime) + TimeSpan.FromMinutes(EffectiveTurnaroundMinutes);
}
