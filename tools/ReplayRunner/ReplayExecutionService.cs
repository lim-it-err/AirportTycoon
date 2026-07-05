using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;

namespace ReplayRunner;

public sealed class ReplayExecutionService
{
    public string Run(string replayPath)
    {
        var replay = ReplayJsonStore.Load(replayPath);
        var scenario = ReplayScenarioLoader.Load(replay.ScenarioPath);
        var outputDirectory = Path.Combine(Path.GetDirectoryName(replayPath) ?? Directory.GetCurrentDirectory(), "replay-output");
        Directory.CreateDirectory(outputDirectory);
        var simLogPath = Path.Combine(outputDirectory, "sim.jsonl");

        using var sink = new JsonLinesSimEventSink(simLogPath);
        var simulation = new M0Simulation(
            new ManualSimClock(scenario.StartTime),
            new SeededRng(replay.Seed),
            scenario,
            sink);

        var currentTime = scenario.StartTime;
        foreach (var command in replay.Commands.OrderBy(command => command.Time))
        {
            if (command.Time > currentTime)
            {
                simulation.AdvanceBy(command.Time - currentTime);
                currentTime = command.Time;
            }

            ApplyCommand(simulation, command);
        }

        simulation.Run(replay.Speed);
        return simLogPath;
    }

    private static void ApplyCommand(M0Simulation simulation, ReplayCommand command)
    {
        switch (command.CommandType)
        {
            case ReplayCommandType.ReassignSlot:
                if (!command.NewSlotTime.HasValue)
                {
                    throw new InvalidOperationException("ReassignSlot 명령에는 newSlotTime 이 필요합니다.");
                }

                simulation.ReassignSlot(command.FlightNumber, command.NewSlotTime.Value);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(command), command.CommandType, "지원하지 않는 리플레이 명령입니다.");
        }
    }
}
