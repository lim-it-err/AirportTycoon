namespace AirportTycoon.Game.Runtime;

public sealed class StandGroupBoardRow
{
    private StandGroupBoardRow(StandGroupBoardRowKind kind, StandGroupDefinition? group, string? standId)
    {
        Kind = kind;
        Group = group;
        StandId = standId;
    }

    public StandGroupBoardRowKind Kind { get; }

    public StandGroupDefinition? Group { get; }

    public string? StandId { get; }

    public static StandGroupBoardRow ForGroup(StandGroupDefinition group)
    {
        return new StandGroupBoardRow(StandGroupBoardRowKind.Group, group, null);
    }

    public static StandGroupBoardRow ForStand(string standId)
    {
        if (string.IsNullOrWhiteSpace(standId))
        {
            throw new ArgumentException("스탠드 ID는 비어 있을 수 없습니다.", nameof(standId));
        }

        return new StandGroupBoardRow(StandGroupBoardRowKind.Stand, null, standId.Trim());
    }
}

public enum StandGroupBoardRowKind
{
    Group,
    Stand,
}
