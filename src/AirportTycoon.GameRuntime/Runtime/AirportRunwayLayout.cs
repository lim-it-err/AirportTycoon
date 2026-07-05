namespace AirportTycoon.Game.Runtime;

public sealed class AirportRunwayLayout
{
    public AirportRunwayLayout(string runwayId, string thresholdNodeId, string exitNodeId, bool active)
    {
        if (string.IsNullOrWhiteSpace(runwayId))
        {
            throw new ArgumentException("활주로 ID는 비어 있을 수 없습니다.", nameof(runwayId));
        }

        if (string.IsNullOrWhiteSpace(thresholdNodeId))
        {
            throw new ArgumentException("활주로 threshold 노드 ID는 비어 있을 수 없습니다.", nameof(thresholdNodeId));
        }

        if (string.IsNullOrWhiteSpace(exitNodeId))
        {
            throw new ArgumentException("활주로 exit 노드 ID는 비어 있을 수 없습니다.", nameof(exitNodeId));
        }

        RunwayId = runwayId;
        ThresholdNodeId = thresholdNodeId;
        ExitNodeId = exitNodeId;
        Active = active;
    }

    public string RunwayId { get; }

    public string ThresholdNodeId { get; }

    public string ExitNodeId { get; }

    public bool Active { get; }
}
