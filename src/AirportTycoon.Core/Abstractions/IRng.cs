namespace AirportTycoon.Core.Abstractions;

public interface IRng
{
    int NextInt(int minInclusive, int maxExclusive);

    double NextDouble();
}
