using AirportTycoon.Core.Abstractions;

namespace AirportTycoon.Core.Simulation;

public sealed class ManualSimClock : ISimClock
{
    public ManualSimClock(TimeSpan initialTime)
    {
        if (initialTime < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(initialTime), "시작 시간은 0 이상이어야 합니다.");
        }

        CurrentTime = initialTime;
    }

    public TimeSpan CurrentTime { get; private set; }

    public void Advance(TimeSpan delta)
    {
        if (delta < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(delta), "시간은 뒤로 흐를 수 없습니다.");
        }

        CurrentTime += delta;
    }
}
