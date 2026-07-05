namespace AirportTycoon.Core.Logging;

public sealed class SimEvent
{
    public SimEvent(TimeSpan time, string type, IEnumerable<SimEventField>? fields = null)
    {
        if (string.IsNullOrWhiteSpace(type))
        {
            throw new ArgumentException("이벤트 타입은 비어 있을 수 없습니다.", nameof(type));
        }

        Time = time;
        Type = type;
        Fields = (fields ?? Array.Empty<SimEventField>()).ToArray();
    }

    public TimeSpan Time { get; }

    public string Type { get; }

    public IReadOnlyList<SimEventField> Fields { get; }
}
