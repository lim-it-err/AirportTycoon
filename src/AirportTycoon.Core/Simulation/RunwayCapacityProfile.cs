namespace AirportTycoon.Core.Simulation;

public sealed class RunwayCapacityProfile
{
    public RunwayCapacityProfile(TimeSpan startTime, TimeSpan endTime, int capacityPerHour, int forecastLeadMinutes = 30, string reason = "Weather", string? runwayId = null)
    {
        if (endTime <= startTime)
        {
            throw new ArgumentException("용량 프로파일 종료 시각은 시작 시각보다 뒤여야 합니다.", nameof(endTime));
        }

        if (capacityPerHour <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacityPerHour), "시간당 용량은 1 이상이어야 합니다.");
        }

        if (forecastLeadMinutes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(forecastLeadMinutes), "예고 리드타임은 0 이상이어야 합니다.");
        }

        StartTime = startTime;
        EndTime = endTime;
        CapacityPerHour = capacityPerHour;
        ForecastLeadMinutes = forecastLeadMinutes;
        Reason = string.IsNullOrWhiteSpace(reason) ? "Weather" : reason;
        RunwayId = string.IsNullOrWhiteSpace(runwayId) ? null : runwayId.Trim();
    }

    public TimeSpan StartTime { get; }

    public TimeSpan EndTime { get; }

    public int CapacityPerHour { get; }

    public int ForecastLeadMinutes { get; }

    public string Reason { get; }

    public string? RunwayId { get; }
}
