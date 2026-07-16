using System.Numerics;

namespace AirportTycoon.Game.Runtime;

public sealed class AirportLayout
{
    private readonly Dictionary<string, AirportLayoutNode> _nodesById;
    private readonly Dictionary<string, string> _standNodeMap;

    public AirportLayout(
        string airportId,
        Vector2 viewportSize,
        IEnumerable<AirportLayoutNode> nodes,
        IEnumerable<AirportLayoutEdge> edges,
        IEnumerable<AirportRunwayLayout> runways,
        IEnumerable<StandGroupDefinition> standGroups,
        IReadOnlyDictionary<string, string> standNodeMap)
    {
        if (string.IsNullOrWhiteSpace(airportId))
        {
            throw new ArgumentException("공항 ID는 비어 있을 수 없습니다.", nameof(airportId));
        }

        AirportId = airportId;
        ViewportSize = viewportSize;
        Nodes = (nodes ?? throw new ArgumentNullException(nameof(nodes))).ToArray();
        Edges = (edges ?? throw new ArgumentNullException(nameof(edges))).ToArray();
        Runways = (runways ?? throw new ArgumentNullException(nameof(runways))).ToArray();
        StandGroups = (standGroups ?? throw new ArgumentNullException(nameof(standGroups))).ToArray();
        StandNodeMap = standNodeMap ?? throw new ArgumentNullException(nameof(standNodeMap));

        _nodesById = Nodes.ToDictionary(node => node.NodeId, StringComparer.OrdinalIgnoreCase);
        _standNodeMap = new Dictionary<string, string>(StandNodeMap, StringComparer.OrdinalIgnoreCase);
    }

    public string AirportId { get; }

    public Vector2 ViewportSize { get; }

    public IReadOnlyList<AirportLayoutNode> Nodes { get; }

    public IReadOnlyList<AirportLayoutEdge> Edges { get; }

    public IReadOnlyList<AirportRunwayLayout> Runways { get; }

    public IReadOnlyList<StandGroupDefinition> StandGroups { get; }

    public IReadOnlyDictionary<string, string> StandNodeMap { get; }

    public AirportLayoutNode GetNode(string nodeId)
    {
        if (!_nodesById.TryGetValue(nodeId, out var node))
        {
            throw new InvalidOperationException($"레이아웃에 존재하지 않는 노드입니다: {nodeId}");
        }

        return node;
    }

    public AirportRunwayLayout GetRunway(string runwayId)
    {
        return Runways.Single(runway => string.Equals(runway.RunwayId, runwayId, StringComparison.OrdinalIgnoreCase));
    }

    public AirportLayoutNode GetStandNode(string standId)
    {
        if (!_standNodeMap.TryGetValue(standId, out var nodeId))
        {
            throw new InvalidOperationException($"레이아웃에 존재하지 않는 스탠드 매핑입니다: {standId}");
        }

        return GetNode(nodeId);
    }

    public IReadOnlyList<string> FindPath(string fromNodeId, string toNodeId)
    {
        if (string.Equals(fromNodeId, toNodeId, StringComparison.OrdinalIgnoreCase))
        {
            return new[] { fromNodeId };
        }

        var adjacency = BuildAdjacency(Edges);
        return FindPathCore(fromNodeId, toNodeId, adjacency);
    }

    public IReadOnlyList<string> FindPathByKinds(string fromNodeId, string toNodeId, params AirportLayoutEdgeKind[] allowedKinds)
    {
        if (allowedKinds is null || allowedKinds.Length == 0)
        {
            throw new ArgumentException("허용 엣지는 최소 1개 이상이어야 합니다.", nameof(allowedKinds));
        }

        if (string.Equals(fromNodeId, toNodeId, StringComparison.OrdinalIgnoreCase))
        {
            return new[] { fromNodeId };
        }

        var allowed = new HashSet<AirportLayoutEdgeKind>(allowedKinds);
        var adjacency = BuildAdjacency(Edges.Where(edge => allowed.Contains(edge.Kind)));
        return FindPathCore(fromNodeId, toNodeId, adjacency);
    }

    private static IReadOnlyList<string> FindPathCore(string fromNodeId, string toNodeId, IReadOnlyDictionary<string, List<string>> adjacency)
    {
        var queue = new Queue<string>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var parents = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        queue.Enqueue(fromNodeId);
        visited.Add(fromNodeId);
        parents[fromNodeId] = null;

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (!adjacency.TryGetValue(current, out var neighbors))
            {
                continue;
            }

            foreach (var neighbor in neighbors)
            {
                if (!visited.Add(neighbor))
                {
                    continue;
                }

                parents[neighbor] = current;
                if (string.Equals(neighbor, toNodeId, StringComparison.OrdinalIgnoreCase))
                {
                    return BuildPath(parents, toNodeId);
                }

                queue.Enqueue(neighbor);
            }
        }

        throw new InvalidOperationException($"레이아웃 경로를 찾지 못했습니다: {fromNodeId} -> {toNodeId}");
    }

    private Dictionary<string, List<string>> BuildAdjacency(IEnumerable<AirportLayoutEdge> edges)
    {
        var adjacency = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var edge in edges)
        {
            if (!adjacency.TryGetValue(edge.FromNodeId, out var from))
            {
                from = new List<string>();
                adjacency[edge.FromNodeId] = from;
            }

            if (!adjacency.TryGetValue(edge.ToNodeId, out var to))
            {
                to = new List<string>();
                adjacency[edge.ToNodeId] = to;
            }

            from.Add(edge.ToNodeId);
            to.Add(edge.FromNodeId);
        }

        return adjacency;
    }

    private static IReadOnlyList<string> BuildPath(IReadOnlyDictionary<string, string?> parents, string targetNodeId)
    {
        var path = new List<string>();
        string? cursor = targetNodeId;
        while (cursor is not null)
        {
            path.Add(cursor);
            cursor = parents[cursor];
        }

        path.Reverse();
        return path;
    }
}
