namespace AirportTycoon.Game.Runtime;

public sealed class StandGroupDefinition
{
    public StandGroupDefinition(string groupId, string title, IEnumerable<string> standIds)
    {
        if (string.IsNullOrWhiteSpace(groupId))
        {
            throw new ArgumentException("스탠드 그룹 ID는 비어 있을 수 없습니다.", nameof(groupId));
        }

        GroupId = groupId.Trim();
        Title = string.IsNullOrWhiteSpace(title) ? GroupId : title.Trim();
        StandIds = (standIds ?? throw new ArgumentNullException(nameof(standIds)))
            .Where(standId => !string.IsNullOrWhiteSpace(standId))
            .Select(standId => standId.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (StandIds.Count == 0)
        {
            throw new ArgumentException("스탠드 그룹은 최소 1개 이상의 standId를 가져야 합니다.", nameof(standIds));
        }
    }

    public string GroupId { get; }

    public string Title { get; }

    public IReadOnlyList<string> StandIds { get; }
}
