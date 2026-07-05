namespace AirportTycoon.Core.Simulation;

public sealed class BusFleetDefinition
{
    public BusFleetDefinition(int count, int roundTripMinutes)
    {
        if (count <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "버스 대수는 1 이상이어야 합니다.");
        }

        if (roundTripMinutes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(roundTripMinutes), "버스 왕복 시간은 1분 이상이어야 합니다.");
        }

        Count = count;
        RoundTripMinutes = roundTripMinutes;
    }

    public int Count { get; }

    public int RoundTripMinutes { get; }
}
