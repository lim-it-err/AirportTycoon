using System.Numerics;

namespace AirportTycoon.Game.Runtime;

public sealed class AirportLayoutNode
{
    public AirportLayoutNode(string nodeId, Vector2 position, AirportLayoutNodeKind kind)
    {
        if (string.IsNullOrWhiteSpace(nodeId))
        {
            throw new ArgumentException("노드 ID는 비어 있을 수 없습니다.", nameof(nodeId));
        }

        NodeId = nodeId;
        Position = position;
        Kind = kind;
    }

    public string NodeId { get; }

    public Vector2 Position { get; }

    public AirportLayoutNodeKind Kind { get; }
}
