namespace AirportTycoon.Core.Replay;

public sealed class ReplaySessionMetadata
{
    public ReplaySessionMetadata(string? version, string? scenePath)
    {
        Version = version;
        ScenePath = scenePath;
    }

    public string? Version { get; }

    public string? ScenePath { get; }
}
