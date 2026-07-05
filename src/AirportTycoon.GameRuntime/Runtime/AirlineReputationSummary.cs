namespace AirportTycoon.Game.Runtime;

public sealed class AirlineReputationSummary
{
    public AirlineReputationSummary(string airlineCode, int averageSatisfaction, int flightCount, string band)
    {
        AirlineCode = airlineCode;
        AverageSatisfaction = averageSatisfaction;
        FlightCount = flightCount;
        Band = band;
    }

    public string AirlineCode { get; }

    public int AverageSatisfaction { get; }

    public int FlightCount { get; }

    public string Band { get; }
}
