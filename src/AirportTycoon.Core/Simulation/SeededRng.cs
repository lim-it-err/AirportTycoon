using AirportTycoon.Core.Abstractions;

namespace AirportTycoon.Core.Simulation;

public sealed class SeededRng : IRng
{
    private readonly Random _random;

    public SeededRng(int seed)
    {
        Seed = seed;
        _random = new Random(seed);
    }

    public int Seed { get; }

    public int NextInt(int minInclusive, int maxExclusive)
    {
        return _random.Next(minInclusive, maxExclusive);
    }

    public double NextDouble()
    {
        return _random.NextDouble();
    }
}
