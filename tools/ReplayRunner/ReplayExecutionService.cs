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
        var allowLegacyPostOccupancyStandReassign = IsLegacyStandReplay(replay);
        var simulation = new M0Simulation(
            new ManualSimClock(scenario.StartTime),
            new SeededRng(replay.Seed),
            scenario,
            sink,
            allowLegacyPostOccupancyStandReassign: allowLegacyPostOccupancyStandReassign);

        if (replay.Metadata is not null)
        {
            EmitGameLifecycleEvents(sink, scenario, replay);
            RunInteractiveReplay(simulation, replay);
            return simLogPath;
        }

        var currentTime = scenario.StartTime;
        foreach (var command in replay.Commands.OrderBy(command => command.Time))
        {
            if (command.Time > currentTime)
            {
                simulation.AdvanceBy(command.Time - currentTime);
                currentTime = command.Time;
            }

            ApplyCommand(simulation, command, replay.Speed);
        }

        simulation.Run(replay.Speed);
        return simLogPath;
    }

    private static void RunInteractiveReplay(M0Simulation simulation, ReplaySession replay)
    {
        var currentSpeed = replay.Speed;
        var commands = new Queue<ReplayCommand>(replay.Commands.OrderBy(command => command.Time));

        simulation.StartSession(currentSpeed);
        while (true)
        {
            while (commands.Count > 0 && commands.Peek().Time <= simulation.CurrentTime)
            {
                currentSpeed = ApplyCommand(simulation, commands.Dequeue(), currentSpeed);
            }

            if (simulation.IsSessionComplete)
            {
                break;
            }

            simulation.AdvanceOneTick(currentSpeed);
        }
    }

    private static void EmitGameLifecycleEvents(JsonLinesSimEventSink sink, AirportScenario scenario, ReplaySession replay)
    {
        sink.Emit(new SimEvent(
            scenario.StartTime,
            "SessionStarted",
            new[]
            {
                SimEventField.FromValue("version", replay.Metadata?.Version ?? string.Empty),
                SimEventField.FromValue("scene", replay.Metadata?.ScenePath ?? string.Empty),
                SimEventField.FromValue("scenario", scenario.ScenarioId),
                SimEventField.FromValue("seed", replay.Seed),
            }));

        sink.Emit(new SimEvent(
            scenario.StartTime,
            "GameBooted",
            new[]
            {
                SimEventField.FromValue("version", replay.Metadata?.Version ?? string.Empty),
                SimEventField.FromValue("scene", replay.Metadata?.ScenePath ?? string.Empty),
            }));
    }

    private static SimulationSpeed ApplyCommand(M0Simulation simulation, ReplayCommand command, SimulationSpeed currentSpeed)
    {
        switch (command.CommandType)
        {
            case ReplayCommandType.ReassignSlot:
                if (!command.NewSlotTime.HasValue)
                {
                    throw new InvalidOperationException("ReassignSlot 명령에는 newSlotTime 이 필요합니다.");
                }

                if (command.UseDeepCascade)
                {
                    simulation.ReassignSlotDeep(command.FlightNumber!, command.NewSlotTime.Value);
                }
                else
                {
                    simulation.ReassignSlot(command.FlightNumber!, command.NewSlotTime.Value);
                }

                return currentSpeed;
            case ReplayCommandType.ReassignStand:
                if (string.IsNullOrWhiteSpace(command.StandId))
                {
                    throw new InvalidOperationException("ReassignStand 명령에는 standId 가 필요합니다.");
                }

                simulation.ReassignStand(command.FlightNumber!, command.StandId);
                return currentSpeed;
            case ReplayCommandType.ShiftRotation:
                if (string.IsNullOrWhiteSpace(command.RotationId) || !command.DeltaMinutes.HasValue)
                {
                    throw new InvalidOperationException("ShiftRotation 명령에는 rotationId 와 deltaMinutes 가 필요합니다.");
                }

                if (command.UseDeepCascade)
                {
                    simulation.ShiftRotationDeep(command.RotationId, command.DeltaMinutes.Value);
                }
                else
                {
                    simulation.ShiftRotation(command.RotationId, command.DeltaMinutes.Value);
                }

                return currentSpeed;
            case ReplayCommandType.SetSpeed:
                if (!command.Speed.HasValue)
                {
                    throw new InvalidOperationException("SetSpeed 명령에는 speed 가 필요합니다.");
                }

                return command.Speed.Value;
            case ReplayCommandType.ConfirmRecoveryQueue:
                simulation.ConfirmRecoveryQueue(command.FlightNumbers);
                return currentSpeed;
            case ReplayCommandType.PriorityDeparture:
                simulation.GrantPriorityDeparture(command.FlightNumber!);
                return currentSpeed;
            case ReplayCommandType.AcceptDiversion:
                simulation.AcceptDiversion(command.RequestId!);
                return currentSpeed;
            case ReplayCommandType.RejectDiversion:
                simulation.RejectDiversion(command.RequestId!);
                return currentSpeed;
            default:
                throw new ArgumentOutOfRangeException(nameof(command), command.CommandType, "지원하지 않는 리플레이 명령입니다.");
        }
    }

    private static bool IsLegacyStandReplay(ReplaySession replay)
    {
        var version = replay.Metadata?.Version;
        if (string.IsNullOrWhiteSpace(version))
        {
            return true;
        }

        version = version.Trim();
        if (version.EndsWith("-dev", StringComparison.OrdinalIgnoreCase))
        {
            version = version[..^4];
        }

        if (!Version.TryParse(version, out var parsed))
        {
            return true;
        }

        return parsed < new Version(0, 4, 0);
    }
}
