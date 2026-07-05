namespace AirportTycoon.Core.Simulation;

public sealed class DiversionRequestDefinition
{
    public DiversionRequestDefinition(
        string requestId,
        TimeSpan requestTime,
        string origin,
        string aircraftTypeId,
        int passengerCount,
        TimeSpan fuelDeadline,
        string arrivalFlightNumber,
        string aircraftId)
    {
        if (string.IsNullOrWhiteSpace(requestId))
        {
            throw new ArgumentException("다이버전 요청 ID는 비어 있을 수 없습니다.", nameof(requestId));
        }

        if (string.IsNullOrWhiteSpace(origin))
        {
            throw new ArgumentException("다이버전 출발지는 비어 있을 수 없습니다.", nameof(origin));
        }

        if (string.IsNullOrWhiteSpace(aircraftTypeId))
        {
            throw new ArgumentException("다이버전 기종은 비어 있을 수 없습니다.", nameof(aircraftTypeId));
        }

        if (passengerCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(passengerCount), "승객 수는 0 이상이어야 합니다.");
        }

        if (fuelDeadline <= requestTime)
        {
            throw new ArgumentException("연료 시한은 요청 시각보다 뒤여야 합니다.", nameof(fuelDeadline));
        }

        if (string.IsNullOrWhiteSpace(arrivalFlightNumber))
        {
            throw new ArgumentException("다이버전 도착편 번호는 비어 있을 수 없습니다.", nameof(arrivalFlightNumber));
        }

        if (string.IsNullOrWhiteSpace(aircraftId))
        {
            throw new ArgumentException("다이버전 기체 ID는 비어 있을 수 없습니다.", nameof(aircraftId));
        }

        RequestId = requestId;
        RequestTime = requestTime;
        Origin = origin;
        AircraftTypeId = aircraftTypeId;
        PassengerCount = passengerCount;
        FuelDeadline = fuelDeadline;
        ArrivalFlightNumber = arrivalFlightNumber;
        AircraftId = aircraftId;
    }

    public string RequestId { get; }

    public TimeSpan RequestTime { get; }

    public string Origin { get; }

    public string AircraftTypeId { get; }

    public int PassengerCount { get; }

    public TimeSpan FuelDeadline { get; }

    public string ArrivalFlightNumber { get; }

    public string AircraftId { get; }
}
