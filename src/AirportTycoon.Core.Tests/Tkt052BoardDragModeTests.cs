using AirportTycoon.Game.Runtime;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt052BoardDragModeTests
{
    [Fact]
    public void StandDragSwitchesBackToStandModeWhenVerticalTravelCrossesOneRow()
    {
        Assert.Equal(
            BoardDragMode.RotationShift,
            BoardDragModeResolver.ResolveStandOriginDrag(deltaX: 8.0f, deltaY: 6.0f, standRowHeight: 56.0f));

        Assert.Equal(
            BoardDragMode.StandChange,
            BoardDragModeResolver.ResolveStandOriginDrag(deltaX: 24.0f, deltaY: 64.0f, standRowHeight: 56.0f));
    }

    [Fact]
    public void StandDragKeepsHorizontalShiftWhenHorizontalTravelDominates()
    {
        Assert.Equal(
            BoardDragMode.RotationShift,
            BoardDragModeResolver.ResolveStandOriginDrag(deltaX: 120.0f, deltaY: 20.0f, standRowHeight: 56.0f));
    }

    [Fact]
    public void StandDragUsesStandModeWhenVerticalTravelDominatesBeforeFullRow()
    {
        Assert.Equal(
            BoardDragMode.StandChange,
            BoardDragModeResolver.ResolveStandOriginDrag(deltaX: 12.0f, deltaY: 28.0f, standRowHeight: 56.0f));
    }
}
