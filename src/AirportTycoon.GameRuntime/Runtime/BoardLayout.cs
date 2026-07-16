namespace AirportTycoon.Game.Runtime;

public sealed record BoardLayout(
    float RowScale,
    float HeaderHeight,
    float RunwayRowHeight,
    float WaitingTrayHeight,
    float StandRowHeight,
    int StandCount,
    int RunwayCount,
    float BottomPadding)
{
    public float RunwayRowsHeight => RunwayRowHeight * Math.Max(1, RunwayCount);

    public float ContentHeight => HeaderHeight + RunwayRowsHeight + WaitingTrayHeight + (StandCount * StandRowHeight) + BottomPadding;

    public float GetStandRowTop(int index)
    {
        if (index < 0 || index >= StandCount)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, "Stand row index is outside the board layout.");
        }

        return HeaderHeight + RunwayRowsHeight + WaitingTrayHeight + (index * StandRowHeight);
    }

    public bool ContainsStandY(int index, float y)
    {
        var top = GetStandRowTop(index);
        return y >= top && y <= top + StandRowHeight;
    }

    public static BoardLayout Create(float viewportHeight, int standCount, BoardLayoutMetrics? metrics = null, int runwayCount = 1)
    {
        var safeMetrics = metrics ?? BoardLayoutMetrics.Default;
        var safeStandCount = Math.Max(0, standCount);
        var safeRunwayCount = Math.Max(1, runwayCount);
        if (viewportHeight <= 0.0f)
        {
            return CreateMinimum(safeStandCount, safeMetrics, safeRunwayCount);
        }

        var available = Math.Max(safeMetrics.MinimumAvailableHeight, viewportHeight - safeMetrics.HeaderHeight - safeMetrics.BottomPadding);
        var natural = (safeMetrics.BaseRunwayRowHeight * safeRunwayCount) + safeMetrics.BaseWaitingTrayHeight + (safeStandCount * safeMetrics.BaseStandRowHeight);
        var rowScale = natural <= 0.0f
            ? 1.0f
            : Math.Min(1.0f, Math.Max(safeMetrics.MinimumRowScale, available / natural));
        var runwayRowHeight = Math.Max(safeMetrics.MinimumRunwayRowHeight, safeMetrics.BaseRunwayRowHeight * rowScale);
        var waitingTrayHeight = Math.Max(safeMetrics.MinimumWaitingTrayHeight, safeMetrics.BaseWaitingTrayHeight * rowScale);
        var standRowHeight = CalculateStandRowHeight(viewportHeight, safeStandCount, safeRunwayCount, rowScale, runwayRowHeight, waitingTrayHeight, safeMetrics);

        return new BoardLayout(rowScale, safeMetrics.HeaderHeight, runwayRowHeight, waitingTrayHeight, standRowHeight, safeStandCount, safeRunwayCount, safeMetrics.BottomPadding);
    }

    public static BoardLayout CreateMinimum(int standCount, BoardLayoutMetrics? metrics = null, int runwayCount = 1)
    {
        var safeMetrics = metrics ?? BoardLayoutMetrics.Default;
        var safeStandCount = Math.Max(0, standCount);
        var safeRunwayCount = Math.Max(1, runwayCount);
        var rowScale = safeMetrics.MinimumRowScale;
        var runwayRowHeight = Math.Max(safeMetrics.MinimumRunwayRowHeight, safeMetrics.BaseRunwayRowHeight * rowScale);
        var waitingTrayHeight = Math.Max(safeMetrics.MinimumWaitingTrayHeight, safeMetrics.BaseWaitingTrayHeight * rowScale);
        var standRowHeight = Math.Max(safeMetrics.MinimumStandRowHeight, safeMetrics.BaseStandRowHeight * rowScale);

        return new BoardLayout(rowScale, safeMetrics.HeaderHeight, runwayRowHeight, waitingTrayHeight, standRowHeight, safeStandCount, safeRunwayCount, safeMetrics.BottomPadding);
    }

    private static float CalculateStandRowHeight(
        float viewportHeight,
        int standCount,
        int runwayCount,
        float rowScale,
        float runwayRowHeight,
        float waitingTrayHeight,
        BoardLayoutMetrics metrics)
    {
        if (standCount == 0 || viewportHeight <= 0.0f)
        {
            return Math.Max(metrics.MinimumStandRowHeight, metrics.BaseStandRowHeight * rowScale);
        }

        var available = Math.Max(metrics.MinimumAvailableHeight, viewportHeight - metrics.HeaderHeight - metrics.BottomPadding);
        var remaining = available - (runwayRowHeight * runwayCount) - waitingTrayHeight;
        return Math.Max(metrics.MinimumStandRowHeight, Math.Min(metrics.MaximumStandRowHeight, remaining / standCount));
    }
}

public sealed record BoardLayoutMetrics(
    float HeaderHeight,
    float BaseRunwayRowHeight,
    float BaseWaitingTrayHeight,
    float BaseStandRowHeight,
    float BottomPadding,
    float MinimumAvailableHeight,
    float MinimumRowScale,
    float MinimumRunwayRowHeight,
    float MinimumWaitingTrayHeight,
    float MinimumStandRowHeight,
    float MaximumStandRowHeight)
{
    public static BoardLayoutMetrics Default { get; } = new(
        HeaderHeight: 32.0f,
        BaseRunwayRowHeight: 64.0f,
        BaseWaitingTrayHeight: 34.0f,
        BaseStandRowHeight: 56.0f,
        BottomPadding: 16.0f,
        MinimumAvailableHeight: 160.0f,
        MinimumRowScale: 0.64f,
        MinimumRunwayRowHeight: 48.0f,
        MinimumWaitingTrayHeight: 28.0f,
        MinimumStandRowHeight: 38.0f,
        MaximumStandRowHeight: 68.0f);
}
