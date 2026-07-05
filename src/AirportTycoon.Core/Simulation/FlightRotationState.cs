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

    public TimeSpan ActualArrivalTime => AssignedArrivalSlotTime + TimeSpan.FromMinutes(CurrentArrivalDelayMinutes);

    public TimeSpan ReadyForDepartureTime => ActualArrivalTime + TimeSpan.FromMinutes(Plan.MinimumTurnaroundMinutes);
}
