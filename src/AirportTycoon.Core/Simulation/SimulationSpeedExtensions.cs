namespace AirportTycoon.Core.Simulation;

public static class SimulationSpeedExtensions
{
    public static TimeSpan ToTickDuration(this SimulationSpeed speed)
    {
        return speed switch
        {
            SimulationSpeed.OneX => TimeSpan.FromMinutes(1),
            SimulationSpeed.FourX => TimeSpan.FromMinutes(4),
            SimulationSpeed.SixteenX => TimeSpan.FromMinutes(16),
            _ => throw new ArgumentOutOfRangeException(nameof(speed), speed, "지원하지 않는 배속입니다."),
        };
    }
}
