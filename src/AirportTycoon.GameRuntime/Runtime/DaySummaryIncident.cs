namespace AirportTycoon.Game.Runtime;

public sealed class DaySummaryIncident
{
    public DaySummaryIncident(TimeSpan time, string title, string severity)
    {
        Time = time;
        Title = title;
        Severity = severity;
    }

    public TimeSpan Time { get; }

    public string Title { get; }

    public string Severity { get; }
}
