using System.Numerics;
using System.Text.Json;
using AirportTycoon.Core.Simulation;

namespace AirportTycoon.Game.Runtime;

public static class AirportLayoutLoader
{
    public static AirportLayout Load(string layoutPath, AirportScenario scenario)
    {
        if (string.IsNullOrWhiteSpace(layoutPath))
        {
            throw new ArgumentException("레이아웃 경로는 비어 있을 수 없습니다.", nameof(layoutPath));
        }

        ArgumentNullException.ThrowIfNull(scenario);

        var fullPath = Path.GetFullPath(layoutPath);
        var dto = JsonSerializer.Deserialize<LayoutDto>(File.ReadAllText(fullPath), new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        }) ?? throw new InvalidOperationException($"레이아웃 JSON 역직렬화에 실패했습니다: {fullPath}");

        var nodes = dto.Nodes.Select(node => new AirportLayoutNode(
            node.NodeId,
            new Vector2(node.X, node.Y),
            ParseNodeKind(node.Kind))).ToArray();
        var edges = dto.Edges.Select(edge => new AirportLayoutEdge(
            edge.From,
            edge.To,
            ParseEdgeKind(edge.Kind))).ToArray();
        var runways = dto.Runways.Select(runway => new AirportRunwayLayout(
            runway.RunwayId,
            runway.ThresholdNode,
            runway.ExitNode,
            runway.Active)).ToArray();
        var standGroups = ResolveStandGroups(dto, scenario);

        Validate(fullPath, scenario, nodes, edges, runways, standGroups, dto.StandNodes);

        return new AirportLayout(
            dto.AirportId,
            new Vector2(dto.Viewport.Width, dto.Viewport.Height),
            nodes,
            edges,
            runways,
            standGroups,
            new Dictionary<string, string>(dto.StandNodes, StringComparer.OrdinalIgnoreCase));
    }

    private static IReadOnlyList<StandGroupDefinition> ResolveStandGroups(LayoutDto dto, AirportScenario scenario)
    {
        var scenarioStandIds = scenario.Stands
            .Select(stand => stand.StandId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (dto.StandGroups.Count > 0)
        {
            return dto.StandGroups
                .Select(group => new
                {
                    group.GroupId,
                    group.Title,
                    StandIds = group.StandIds.Where(scenarioStandIds.Contains).ToArray(),
                })
                .Where(group => group.StandIds.Length > 0)
                .Select(group => new StandGroupDefinition(group.GroupId, group.Title, group.StandIds))
                .ToArray();
        }

        if (scenario.Stands.Count == 0)
        {
            return Array.Empty<StandGroupDefinition>();
        }

        return new[]
        {
            new StandGroupDefinition(
                "ALL",
                "게이트",
                scenario.Stands.Select(stand => stand.StandId)),
        };
    }

    private static void Validate(
        string layoutPath,
        AirportScenario scenario,
        IReadOnlyList<AirportLayoutNode> nodes,
        IReadOnlyList<AirportLayoutEdge> edges,
        IReadOnlyList<AirportRunwayLayout> runways,
        IReadOnlyList<StandGroupDefinition> standGroups,
        IReadOnlyDictionary<string, string> standNodes)
    {
        var nodeMap = new Dictionary<string, AirportLayoutNode>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in nodes)
        {
            if (!nodeMap.TryAdd(node.NodeId, node))
            {
                throw new InvalidOperationException($"레이아웃 검증 실패({layoutPath}): 중복 nodeId 입니다: {node.NodeId}");
            }
        }

        foreach (var edge in edges)
        {
            if (!nodeMap.ContainsKey(edge.FromNodeId) || !nodeMap.ContainsKey(edge.ToNodeId))
            {
                throw new InvalidOperationException($"레이아웃 검증 실패({layoutPath}): edge 가 존재하지 않는 노드를 참조합니다: {edge.FromNodeId}->{edge.ToNodeId}");
            }
        }

        foreach (var runway in runways)
        {
            if (!nodeMap.ContainsKey(runway.ThresholdNodeId) || !nodeMap.ContainsKey(runway.ExitNodeId))
            {
                throw new InvalidOperationException($"레이아웃 검증 실패({layoutPath}): runway 가 존재하지 않는 노드를 참조합니다: {runway.RunwayId}");
            }
        }

        foreach (var stand in scenario.Stands)
        {
            if (!standNodes.TryGetValue(stand.StandId, out var nodeId))
            {
                throw new InvalidOperationException($"레이아웃 검증 실패({layoutPath}): standNodes 에 시나리오 스탠드가 누락되었습니다: {stand.StandId}");
            }

            if (!nodeMap.TryGetValue(nodeId, out var standNode) || standNode.Kind != AirportLayoutNodeKind.Stand)
            {
                throw new InvalidOperationException($"레이아웃 검증 실패({layoutPath}): standNodes 가 유효한 stand 노드를 가리키지 않습니다: {stand.StandId}->{nodeId}");
            }
        }

        foreach (var pair in standNodes)
        {
            if (!nodeMap.ContainsKey(pair.Value))
            {
                throw new InvalidOperationException($"레이아웃 검증 실패({layoutPath}): standNodes 가 존재하지 않는 노드를 참조합니다: {pair.Key}->{pair.Value}");
            }
        }

        var scenarioStandIds = scenario.Stands.Select(stand => stand.StandId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var groupedStandIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in standGroups)
        {
            foreach (var standId in group.StandIds)
            {
                if (!scenarioStandIds.Contains(standId))
                {
                    throw new InvalidOperationException($"레이아웃 검증 실패({layoutPath}): standGroups 가 시나리오에 없는 스탠드를 참조합니다: {group.GroupId}->{standId}");
                }

                if (!groupedStandIds.Add(standId))
                {
                    throw new InvalidOperationException($"레이아웃 검증 실패({layoutPath}): standGroups 에 중복 스탠드가 있습니다: {standId}");
                }
            }
        }

        foreach (var standId in scenarioStandIds)
        {
            if (!groupedStandIds.Contains(standId))
            {
                throw new InvalidOperationException($"레이아웃 검증 실패({layoutPath}): standGroups 에 시나리오 스탠드가 누락되었습니다: {standId}");
            }
        }
    }

    private static AirportLayoutNodeKind ParseNodeKind(string kind)
    {
        return kind.Trim().ToLowerInvariant() switch
        {
            "runwayend" => AirportLayoutNodeKind.RunwayEnd,
            "holdpoint" => AirportLayoutNodeKind.HoldPoint,
            "taxi" => AirportLayoutNodeKind.Taxi,
            "stand" => AirportLayoutNodeKind.Stand,
            "busgate" => AirportLayoutNodeKind.BusGate,
            _ => throw new InvalidOperationException($"알 수 없는 layout node kind 입니다: {kind}"),
        };
    }

    private static AirportLayoutEdgeKind ParseEdgeKind(string kind)
    {
        return kind.Trim().ToLowerInvariant() switch
        {
            "runway" => AirportLayoutEdgeKind.Runway,
            "taxiway" => AirportLayoutEdgeKind.Taxiway,
            "busroad" => AirportLayoutEdgeKind.BusRoad,
            _ => throw new InvalidOperationException($"알 수 없는 layout edge kind 입니다: {kind}"),
        };
    }

    private sealed class LayoutDto
    {
        public string AirportId { get; set; } = string.Empty;

        public ViewportDto Viewport { get; set; } = new();

        public List<NodeDto> Nodes { get; set; } = new();

        public List<EdgeDto> Edges { get; set; } = new();

        public List<RunwayDto> Runways { get; set; } = new();

        public List<StandGroupDto> StandGroups { get; set; } = new();

        public Dictionary<string, string> StandNodes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class ViewportDto
    {
        public float Width { get; set; }

        public float Height { get; set; }
    }

    private sealed class NodeDto
    {
        public string NodeId { get; set; } = string.Empty;

        public float X { get; set; }

        public float Y { get; set; }

        public string Kind { get; set; } = string.Empty;
    }

    private sealed class EdgeDto
    {
        public string From { get; set; } = string.Empty;

        public string To { get; set; } = string.Empty;

        public string Kind { get; set; } = string.Empty;
    }

    private sealed class RunwayDto
    {
        public string RunwayId { get; set; } = string.Empty;

        public string ThresholdNode { get; set; } = string.Empty;

        public string ExitNode { get; set; } = string.Empty;

        public bool Active { get; set; }
    }

    private sealed class StandGroupDto
    {
        public string GroupId { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;

        public List<string> StandIds { get; set; } = new();
    }
}
