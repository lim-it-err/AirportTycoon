using AirportTycoon.Core.Abstractions;

namespace AirportTycoon.Core.Logging;

public sealed class CompositeSimEventSink : ISimEventSink, IDisposable
{
    private readonly ISimEventSink[] _sinks;

    public CompositeSimEventSink(params ISimEventSink[] sinks)
    {
        if (sinks is null || sinks.Length == 0)
        {
            throw new ArgumentException("하나 이상의 이벤트 싱크가 필요합니다.", nameof(sinks));
        }

        _sinks = sinks;
    }

    public void Emit(SimEvent simEvent)
    {
        foreach (var sink in _sinks)
        {
            sink.Emit(simEvent);
        }
    }

    public void Dispose()
    {
        foreach (var sink in _sinks.OfType<IDisposable>())
        {
            sink.Dispose();
        }
    }
}
