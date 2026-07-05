namespace AirportTycoon.Core.Simulation;

public sealed class ReassignAffectedFlight
{
    public ReassignAffectedFlight(string flightNumber, int delayDeltaMinutes, int predictedDelayMinutes)
    {
        FlightNumber = flightNumber ?? throw new ArgumentNullException(nameof(flightNumber));
        DelayDeltaMinutes = delayDeltaMinutes;
        PredictedDelayMinutes = predictedDelayMinutes;
    }

    public string FlightNumber { get; }

    public int DelayDeltaMinutes { get; }

    public int PredictedDelayMinutes { get; }
}
