using AirportTycoon.Core.Logging;

namespace AirportTycoon.Core.Abstractions;

public interface ISimEventSink
{
    void Emit(SimEvent simEvent);
}
