using AirportTycoon.Core.Simulation;

namespace AirportTycoon.Core.Replay;

public sealed class ReplayCommand
{
    public ReplayCommand(TimeSpan time, ReplayCommandType commandType, string? flightNumber = null, TimeSpan? newSlotTime = null, SimulationSpeed? speed = null, string? standId = null)
    {
        switch (commandType)
        {
            case ReplayCommandType.ReassignSlot:
                if (string.IsNullOrWhiteSpace(flightNumber))
                {
                    throw new ArgumentException("재배정 명령에는 항공편 번호가 필요합니다.", nameof(flightNumber));
                }

                if (!newSlotTime.HasValue)
                {
                    throw new ArgumentException("재배정 명령에는 새 슬롯 시각이 필요합니다.", nameof(newSlotTime));
                }

                break;
            case ReplayCommandType.ReassignStand:
                if (string.IsNullOrWhiteSpace(flightNumber))
                {
                    throw new ArgumentException("스탠드 재배정 명령에는 항공편 번호가 필요합니다.", nameof(flightNumber));
                }

                if (string.IsNullOrWhiteSpace(standId))
                {
                    throw new ArgumentException("스탠드 재배정 명령에는 standId 가 필요합니다.", nameof(standId));
                }

                break;
            case ReplayCommandType.SetSpeed:
                if (!speed.HasValue)
                {
                    throw new ArgumentException("배속 변경 명령에는 대상 배속이 필요합니다.", nameof(speed));
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(commandType), commandType, "지원하지 않는 리플레이 명령입니다.");
        }

        Time = time;
        CommandType = commandType;
        FlightNumber = flightNumber;
        NewSlotTime = newSlotTime;
        Speed = speed;
        StandId = standId;
    }

    public TimeSpan Time { get; }

    public ReplayCommandType CommandType { get; }

    public string? FlightNumber { get; }

    public TimeSpan? NewSlotTime { get; }

    public SimulationSpeed? Speed { get; }

    public string? StandId { get; }
}
