using AirportTycoon.Core.Logging;

namespace AirportTycoon.Game.Runtime;

public sealed class WarningCenterEntry
{
    public WarningCenterEntry(string key, string title, string summary, string? targetFlight, TimeSpan time, int sequence)
    {
        Key = string.IsNullOrWhiteSpace(key) ? throw new ArgumentException("경고 키는 비어 있을 수 없습니다.", nameof(key)) : key;
        Title = title ?? string.Empty;
        Summary = summary ?? string.Empty;
        TargetFlight = targetFlight;
        Time = time;
        Sequence = sequence;
    }

    public string Key { get; }

    public string Title { get; }

    public string Summary { get; }

    public string? TargetFlight { get; }

    public TimeSpan Time { get; }

    public int Sequence { get; }
}
