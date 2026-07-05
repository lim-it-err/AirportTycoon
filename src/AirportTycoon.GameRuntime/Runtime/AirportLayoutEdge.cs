namespace AirportTycoon.Game.Runtime;

public sealed class AirportLayoutEdge
{
    public AirportLayoutEdge(string fromNodeId, string toNodeId, AirportLayoutEdgeKind kind)
    {
        if (string.IsNullOrWhiteSpace(fromNodeId))
        {
            throw new ArgumentException("출발 노드 ID는 비어 있을 수 없습니다.", nameof(fromNodeId));
        }

        if (string.IsNullOrWhiteSpace(toNodeId))
        {
            throw new ArgumentException("도착 노드 ID는 비어 있을 수 없습니다.", nameof(toNodeId));
        }

        FromNodeId = fromNodeId;
        ToNodeId = toNodeId;
        Kind = kind;
    }

    public string FromNodeId { get; }

    public string ToNodeId { get; }

    public AirportLayoutEdgeKind Kind { get; }
}
