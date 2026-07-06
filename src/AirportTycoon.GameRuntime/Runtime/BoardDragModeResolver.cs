namespace AirportTycoon.Game.Runtime;

public static class BoardDragModeResolver
{
    public static BoardDragMode ResolveStandOriginDrag(float deltaX, float deltaY, float standRowHeight)
    {
        var absoluteX = Math.Abs(deltaX);
        var absoluteY = Math.Abs(deltaY);
        return absoluteY > absoluteX || absoluteY >= standRowHeight
            ? BoardDragMode.StandChange
            : BoardDragMode.RotationShift;
    }
}
