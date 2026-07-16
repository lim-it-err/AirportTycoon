using AirportTycoon.Game.Runtime;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt044BoardLayoutTests
{
    [Fact]
    public void MinimumLayoutContainsEveryStandRowInsideContentHeight()
    {
        var layout = BoardLayout.CreateMinimum(standCount: 7);

        for (var index = 0; index < layout.StandCount; index++)
        {
            var top = layout.GetStandRowTop(index);
            Assert.True(top >= layout.HeaderHeight);
            Assert.True(top + layout.StandRowHeight <= layout.ContentHeight - layout.BottomPadding + 0.001f);
        }
    }

    [Fact]
    public void SmallViewportIsPromotedBeforeLayoutSoLowerRowsRemainReachable()
    {
        var minimumHeight = BoardLayout.CreateMinimum(standCount: 7).ContentHeight;
        var layout = BoardLayout.Create(Math.Max(220.0f, minimumHeight), standCount: 7);
        var lastRowBottom = layout.GetStandRowTop(6) + layout.StandRowHeight;

        Assert.True(lastRowBottom < minimumHeight);
        Assert.True(layout.ContainsStandY(6, layout.GetStandRowTop(6) + 1.0f));
    }

    [Fact]
    public void LargerViewportExpandsRowsWithoutExceedingMaximumHeight()
    {
        var layout = BoardLayout.Create(viewportHeight: 720.0f, standCount: 7);

        Assert.InRange(layout.StandRowHeight, 38.0f, 68.0f);
        Assert.True(layout.ContentHeight <= 720.0f);
    }

    [Fact]
    public void MultiRunwayLayoutPushesStandRowsBelowAllRunwayRows()
    {
        var layout = BoardLayout.CreateMinimum(standCount: 3, runwayCount: 3);

        Assert.Equal(3, layout.RunwayCount);
        Assert.Equal(layout.RunwayRowHeight * 3, layout.RunwayRowsHeight);
        Assert.True(layout.GetStandRowTop(0) >= layout.HeaderHeight + layout.RunwayRowsHeight + layout.WaitingTrayHeight);
    }
}
