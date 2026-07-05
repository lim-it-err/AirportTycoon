namespace AirportTycoon.Core.Replay;

public sealed class ReplayCommand
{
    public ReplayCommand(TimeSpan time, ReplayCommandType commandType, string flightNumber, TimeSpan? newSlotTime)
    {
        if (string.IsNullOrWhiteSpace(flightNumber))
        {
            throw new ArgumentException("항공편 번호는 비어 있을 수 없습니다.", nameof(flightNumber));
        }

        Time = time;
        CommandType = commandType;
        FlightNumber = flightNumber;
        NewSlotTime = newSlotTime;
    }

    public TimeSpan Time { get; }

    public ReplayCommandType CommandType { get; }

    public string FlightNumber { get; }

    public TimeSpan? NewSlotTime { get; }
}
