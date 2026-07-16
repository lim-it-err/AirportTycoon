namespace AirportTycoon.Game.Runtime;

public static class StandGroupBoardPlanner
{
    public static IReadOnlyList<StandGroupBoardRow> BuildRows(
        IEnumerable<string> standIds,
        IEnumerable<StandGroupDefinition>? standGroups,
        IReadOnlySet<string>? collapsedGroupIds = null)
    {
        var orderedStandIds = (standIds ?? throw new ArgumentNullException(nameof(standIds)))
            .Where(standId => !string.IsNullOrWhiteSpace(standId))
            .Select(standId => standId.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (orderedStandIds.Length == 0)
        {
            return Array.Empty<StandGroupBoardRow>();
        }

        var groups = NormalizeGroups(orderedStandIds, standGroups).ToArray();
        if (groups.Length <= 1)
        {
            return orderedStandIds
                .Select(StandGroupBoardRow.ForStand)
                .ToArray();
        }

        var collapsed = collapsedGroupIds ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rows = new List<StandGroupBoardRow>();
        foreach (var group in groups)
        {
            rows.Add(StandGroupBoardRow.ForGroup(group));
            if (collapsed.Contains(group.GroupId))
            {
                continue;
            }

            var groupStandIds = group.StandIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var standId in orderedStandIds)
            {
                if (groupStandIds.Contains(standId))
                {
                    rows.Add(StandGroupBoardRow.ForStand(standId));
                }
            }
        }

        return rows;
    }

    public static IReadOnlyList<StandGroupDefinition> NormalizeGroups(
        IEnumerable<string> standIds,
        IEnumerable<StandGroupDefinition>? standGroups)
    {
        var knownStandIds = (standIds ?? throw new ArgumentNullException(nameof(standIds)))
            .Where(standId => !string.IsNullOrWhiteSpace(standId))
            .Select(standId => standId.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (knownStandIds.Length == 0)
        {
            return Array.Empty<StandGroupDefinition>();
        }

        var knownStandSet = knownStandIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var groups = new List<StandGroupDefinition>();
        var groupedStandIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in standGroups ?? Array.Empty<StandGroupDefinition>())
        {
            var groupStandIds = group.StandIds
                .Where(knownStandSet.Contains)
                .ToArray();
            if (groupStandIds.Length == 0)
            {
                continue;
            }

            groups.Add(new StandGroupDefinition(group.GroupId, group.Title, groupStandIds));
            foreach (var standId in groupStandIds)
            {
                groupedStandIds.Add(standId);
            }
        }

        var ungroupedStandIds = knownStandIds
            .Where(standId => !groupedStandIds.Contains(standId))
            .ToArray();
        if (ungroupedStandIds.Length > 0)
        {
            groups.Add(new StandGroupDefinition("UNGROUPED", "기타 게이트", ungroupedStandIds));
        }

        if (groups.Count == 0)
        {
            groups.Add(new StandGroupDefinition("ALL", "게이트", knownStandIds));
        }

        return groups;
    }
}
