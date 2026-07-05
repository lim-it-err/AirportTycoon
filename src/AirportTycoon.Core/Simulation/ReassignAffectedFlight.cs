namespace AirportTycoon.Core.Simulation;

public sealed class ReassignAffectedFlight
{
    public ReassignAffectedFlight(
        string flightNumber,
        int delayDeltaMinutes,
        int predictedDelayMinutes,
        bool isCurfewThreat = false,
        int cascadeDepth = 0,
        int holdingDelayMinutes = 0,
        int holdingBudgetMinutes = 0)
    {
        FlightNumber = flightNumber ?? throw new ArgumentNullException(nameof(flightNumber));
        DelayDeltaMinutes = delayDeltaMinutes;
        PredictedDelayMinutes = predictedDelayMinutes;
        IsCurfewThreat = isCurfewThreat;
        CascadeDepth = cascadeDepth;
        HoldingDelayMinutes = holdingDelayMinutes;
        HoldingBudgetMinutes = holdingBudgetMinutes;
    }

    public string FlightNumber { get; }

    public int DelayDeltaMinutes { get; }

    public int PredictedDelayMinutes { get; }

    public bool IsCurfewThreat { get; }

    public int CascadeDepth { get; }

    public int HoldingDelayMinutes { get; }

    public int HoldingBudgetMinutes { get; }

    public int HoldingRemainingMinutes => HoldingBudgetMinutes - HoldingDelayMinutes;

    public bool IsFuelLow => HoldingBudgetMinutes > 0 && HoldingRemainingMinutes <= Math.Ceiling(HoldingBudgetMinutes * 0.2d);

    public bool IsFuelExceeded => HoldingBudgetMinutes > 0 && HoldingDelayMinutes > HoldingBudgetMinutes;
}
