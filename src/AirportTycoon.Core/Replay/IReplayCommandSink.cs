namespace AirportTycoon.Core.Replay;

public interface IReplayCommandSink
{
    void Record(ReplayCommand command);
}
