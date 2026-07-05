using AirportTycoon.Core.Simulation;

namespace AirportTycoon.Core.Replay;

public sealed class ReplayCommand
{
    public ReplayCommand(TimeSpan time, ReplayCommandType commandType, string? flightNumber = null, TimeSpan? newSlotTime = null, SimulationSpeed? speed = null, string? standId = null, string? rotationId = null, int? deltaMinutes = null, bool useDeepCascade = false, IEnumerable<string>? flightNumbers = null, string? requestId = null)
    {
        var flightNumberList = (flightNumbers ?? Array.Empty<string>())
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Select(item => item.Trim())
            .ToArray();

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
            case ReplayCommandType.ShiftRotation:
                if (string.IsNullOrWhiteSpace(rotationId))
                {
                    throw new ArgumentException("로테이션 시프트 명령에는 rotationId 가 필요합니다.", nameof(rotationId));
                }

                if (!deltaMinutes.HasValue)
                {
                    throw new ArgumentException("로테이션 시프트 명령에는 deltaMinutes 가 필요합니다.", nameof(deltaMinutes));
                }

                break;
            case ReplayCommandType.SetSpeed:
                if (!speed.HasValue)
                {
                    throw new ArgumentException("배속 변경 명령에는 대상 배속이 필요합니다.", nameof(speed));
                }

                break;
            case ReplayCommandType.ConfirmRecoveryQueue:
                if (flightNumberList.Length == 0)
                {
                    throw new ArgumentException("복구 큐 확정 명령에는 항공편 순서가 필요합니다.", nameof(flightNumbers));
                }

                break;
            case ReplayCommandType.PriorityDeparture:
                if (string.IsNullOrWhiteSpace(flightNumber))
                {
                    throw new ArgumentException("우선 출발 명령에는 항공편 번호가 필요합니다.", nameof(flightNumber));
                }

                break;
            case ReplayCommandType.AcceptDiversion:
            case ReplayCommandType.RejectDiversion:
                if (string.IsNullOrWhiteSpace(requestId))
                {
                    throw new ArgumentException("다이버전 결정 명령에는 requestId 가 필요합니다.", nameof(requestId));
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
        RotationId = rotationId;
        DeltaMinutes = deltaMinutes;
        UseDeepCascade = useDeepCascade;
        FlightNumbers = flightNumberList;
        RequestId = requestId;
    }

    public TimeSpan Time { get; }

    public ReplayCommandType CommandType { get; }

    public string? FlightNumber { get; }

    public TimeSpan? NewSlotTime { get; }

    public SimulationSpeed? Speed { get; }

    public string? StandId { get; }

    public string? RotationId { get; }

    public int? DeltaMinutes { get; }

    public bool UseDeepCascade { get; }

    public IReadOnlyList<string> FlightNumbers { get; }

    public string? RequestId { get; }
}
