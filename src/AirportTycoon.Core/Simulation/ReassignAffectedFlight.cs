namespace AirportTycoon.Core.Simulation;

public sealed class ReassignAffectedFlight
{
    public ReassignAffectedFlight(string flightNumber, int delayDeltaMinutes, int predictedDelayMinutes, bool isCurfewThreat = false, int cascadeDepth = 0)
    {
        FlightNumber = flightNumber ?? throw new ArgumentNullException(nameof(flightNumber));
        DelayDeltaMinutes = delayDeltaMinutes;
        PredictedDelayMinutes = predictedDelayMinutes;
        IsCurfewThreat = isCurfewThreat;
        CascadeDepth = cascadeDepth;
    }

    public string FlightNumber { get; }

    public int DelayDeltaMinutes { get; }

    public int PredictedDelayMinutes { get; }

    public bool IsCurfewThreat { get; }

    public int CascadeDepth { get; }
}
