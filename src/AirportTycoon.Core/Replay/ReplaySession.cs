using AirportTycoon.Core.Simulation;

namespace AirportTycoon.Core.Replay;

public sealed class ReplaySession
{
    public ReplaySession(int seed, string scenarioPath, SimulationSpeed speed, IEnumerable<ReplayCommand> commands, ReplaySessionMetadata? metadata = null)
    {
        if (string.IsNullOrWhiteSpace(scenarioPath))
        {
            throw new ArgumentException("시나리오 경로는 비어 있을 수 없습니다.", nameof(scenarioPath));
        }

        Seed = seed;
        ScenarioPath = scenarioPath;
        Speed = speed;
        Commands = (commands ?? throw new ArgumentNullException(nameof(commands))).ToArray();
        Metadata = metadata;
    }

    public int Seed { get; }

    public string ScenarioPath { get; }

    public SimulationSpeed Speed { get; }

    public IReadOnlyList<ReplayCommand> Commands { get; }

    public ReplaySessionMetadata? Metadata { get; }
}
