using AirportTycoon.Core.Abstractions;

namespace AirportTycoon.Core.Logging;

public abstract class SequencedSimEventSink : ISimEventSink
{
    private int _nextSequence;

    public void Emit(SimEvent simEvent)
    {
        if (simEvent is null)
        {
            throw new ArgumentNullException(nameof(simEvent));
        }

        var record = new SimEventRecord(
            simEvent.Time,
            checked(++_nextSequence),
            simEvent.Type,
            simEvent.Fields);

        WriteRecord(record);
    }

    protected abstract void WriteRecord(SimEventRecord record);
}
