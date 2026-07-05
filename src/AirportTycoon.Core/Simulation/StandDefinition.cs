namespace AirportTycoon.Core.Simulation;

public sealed class StandDefinition
{
    public StandDefinition(string standId, StandType type)
    {
        if (string.IsNullOrWhiteSpace(standId))
        {
            throw new ArgumentException("스탠드 ID는 비어 있을 수 없습니다.", nameof(standId));
        }

        StandId = standId;
        Type = type;
    }

    public string StandId { get; }

    public StandType Type { get; }
}
