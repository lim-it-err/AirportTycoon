namespace AirportTycoon.Core.Abstractions;

public interface ISimClock
{
    TimeSpan CurrentTime { get; }

    void Advance(TimeSpan delta);
}
