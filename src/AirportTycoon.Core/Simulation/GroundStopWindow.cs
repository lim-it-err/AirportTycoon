namespace AirportTycoon.Core.Simulation;

public sealed class GroundStopWindow
{
    public GroundStopWindow(TimeSpan startTime, TimeSpan endTime, string origin, int delayMinutes, string reason = "CapacityExceeded")
    {
        if (endTime <= startTime)
        {
            throw new ArgumentException("그라운드 스톱 종료 시각은 시작 시각보다 뒤여야 합니다.", nameof(endTime));
        }

        if (string.IsNullOrWhiteSpace(origin))
        {
            throw new ArgumentException("출발지 코드는 비어 있을 수 없습니다.", nameof(origin));
        }

        if (delayMinutes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(delayMinutes), "그라운드 스톱 지연 시간은 1분 이상이어야 합니다.");
        }

        StartTime = startTime;
        EndTime = endTime;
        Origin = origin;
        DelayMinutes = delayMinutes;
        Reason = string.IsNullOrWhiteSpace(reason) ? "CapacityExceeded" : reason;
    }

    public TimeSpan StartTime { get; }

    public TimeSpan EndTime { get; }

    public string Origin { get; }

    public int DelayMinutes { get; }

    public string Reason { get; }
}
