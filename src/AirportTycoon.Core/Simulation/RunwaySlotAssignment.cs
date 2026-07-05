namespace AirportTycoon.Core.Simulation;

public sealed class RunwaySlotAssignment
{
    public RunwaySlotAssignment(string runwayId, string flightNumber, TimeSpan slotTime, RunwayOperationType operationType)
    {
        if (string.IsNullOrWhiteSpace(runwayId))
        {
            throw new ArgumentException("활주로 ID는 비어 있을 수 없습니다.", nameof(runwayId));
        }

        if (string.IsNullOrWhiteSpace(flightNumber))
        {
            throw new ArgumentException("항공편 번호는 비어 있을 수 없습니다.", nameof(flightNumber));
        }

        RunwayId = runwayId;
        FlightNumber = flightNumber;
        SlotTime = slotTime;
        OperationType = operationType;
    }

    public string RunwayId { get; }

    public string FlightNumber { get; }

    public TimeSpan SlotTime { get; }

    public RunwayOperationType OperationType { get; }
}
