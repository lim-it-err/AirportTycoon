namespace AirportTycoon.Core.Simulation;

public sealed class RunwayClosureWindow
{
    public RunwayClosureWindow(TimeSpan startTime, TimeSpan endTime, string reason = "RunwayClosed", int diversionAfterMinutes = 45, string? runwayId = null)
    {
        if (endTime <= startTime)
        {
            throw new ArgumentException("활주로 폐쇄 종료 시각은 시작 시각보다 뒤여야 합니다.", nameof(endTime));
        }

        if (diversionAfterMinutes < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(diversionAfterMinutes), "회항 기준 시간은 1분 이상이어야 합니다.");
        }

        StartTime = startTime;
        EndTime = endTime;
        Reason = string.IsNullOrWhiteSpace(reason) ? "RunwayClosed" : reason;
        DiversionAfterMinutes = diversionAfterMinutes;
        RunwayId = string.IsNullOrWhiteSpace(runwayId) ? null : runwayId.Trim();
    }

    public TimeSpan StartTime { get; }

    public TimeSpan EndTime { get; }

    public string Reason { get; }

    public int DiversionAfterMinutes { get; }

    public string? RunwayId { get; }
}
