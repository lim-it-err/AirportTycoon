using AirportTycoon.Core.Abstractions;
using AirportTycoon.Core.Logging;

namespace AirportTycoon.Core.Simulation;

public sealed class DummySimulation
{
    private readonly ISimClock _clock;
    private readonly IRng _rng;
    private readonly ISimEventSink _eventSink;

    public DummySimulation(ISimClock clock, IRng rng, ISimEventSink eventSink)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _rng = rng ?? throw new ArgumentNullException(nameof(rng));
        _eventSink = eventSink ?? throw new ArgumentNullException(nameof(eventSink));
    }

    public void Run(int stepCount = 4)
    {
        if (stepCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(stepCount), "시뮬레이션 단계 수는 1 이상이어야 합니다.");
        }

        _eventSink.Emit(new SimEvent(
            _clock.CurrentTime,
            "SimulationStarted",
            new[]
            {
                SimEventField.FromValue("stepCount", stepCount),
            }));

        for (var step = 1; step <= stepCount; step++)
        {
            var delayMinutes = _rng.NextInt(2, 8);
            var queueDepth = _rng.NextInt(0, 4);
            _clock.Advance(TimeSpan.FromMinutes(delayMinutes));

            _eventSink.Emit(new SimEvent(
                _clock.CurrentTime,
                "DummyTick",
                new[]
                {
                    SimEventField.FromValue("step", step),
                    SimEventField.FromValue("delayMin", delayMinutes),
                    SimEventField.FromValue("queueDepth", queueDepth),
                }));
        }

        _eventSink.Emit(new SimEvent(
            _clock.CurrentTime,
            "SimulationFinished",
            new[]
            {
                SimEventField.FromValue("stepCount", stepCount),
            }));
    }
}
