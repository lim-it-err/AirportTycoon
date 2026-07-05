namespace AirportTycoon.Core.Logging;

public sealed class InMemorySimEventSink : SequencedSimEventSink
{
    private readonly List<SimEventRecord> _records = new();

    public IReadOnlyList<SimEventRecord> Records => _records;

    public IReadOnlyList<string> JsonLines => _records.Select(record => record.ToJsonLine()).ToArray();

    protected override void WriteRecord(SimEventRecord record)
    {
        _records.Add(record);
    }
}
