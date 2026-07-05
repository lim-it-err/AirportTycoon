namespace AirportTycoon.Core.Simulation;

public sealed class AircraftTypeDefinition
{
    public AircraftTypeDefinition(string typeId, AircraftSizeClass sizeClass, int seats, int baseTurnaroundMinutes)
    {
        if (string.IsNullOrWhiteSpace(typeId))
        {
            throw new ArgumentException("기종 ID는 비어 있을 수 없습니다.", nameof(typeId));
        }

        if (seats <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seats), "좌석 수는 1 이상이어야 합니다.");
        }

        if (baseTurnaroundMinutes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(baseTurnaroundMinutes), "기본 턴어라운드 시간은 1분 이상이어야 합니다.");
        }

        TypeId = typeId;
        SizeClass = sizeClass;
        Seats = seats;
        BaseTurnaroundMinutes = baseTurnaroundMinutes;
    }

    public string TypeId { get; }

    public AircraftSizeClass SizeClass { get; }

    public int Seats { get; }

    public int BaseTurnaroundMinutes { get; }
}
