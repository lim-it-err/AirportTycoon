using System.Text.Json;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;

namespace AirportTycoon.Core.Replay;

public sealed class ReplayJsonStore : IReplayCommandSink
{
    private readonly string _replayPath;
    private readonly int _seed;
    private readonly string _scenarioPath;
    private readonly SimulationSpeed _speed;
    private readonly ReplaySessionMetadata? _metadata;
    private readonly List<ReplayCommand> _commands = new();

    public ReplayJsonStore(string replayPath, int seed, string scenarioPath, SimulationSpeed speed, ReplaySessionMetadata? metadata = null)
    {
        _replayPath = replayPath ?? throw new ArgumentNullException(nameof(replayPath));
        _seed = seed;
        _scenarioPath = scenarioPath ?? throw new ArgumentNullException(nameof(scenarioPath));
        _speed = speed;
        _metadata = metadata;

        var directory = Path.GetDirectoryName(replayPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        Persist();
    }

    public void Record(ReplayCommand command)
    {
        _commands.Add(command);
        Persist();
    }

    public static ReplaySession Load(string replayPath)
    {
        var dto = JsonSerializer.Deserialize<ReplaySessionDto>(File.ReadAllText(replayPath), new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        }) ?? throw new InvalidOperationException("replay.json 역직렬화에 실패했습니다.");

        return new ReplaySession(
            dto.Seed,
            dto.ScenarioPath,
            Enum.Parse<SimulationSpeed>(dto.Speed, ignoreCase: true),
            dto.Commands.Select(command => new ReplayCommand(
                ParseTime(command.Time),
                Enum.Parse<ReplayCommandType>(command.CommandType, ignoreCase: true),
                command.FlightNumber,
                string.IsNullOrWhiteSpace(command.NewSlotTime) ? null : ParseTime(command.NewSlotTime),
                string.IsNullOrWhiteSpace(command.Speed) ? null : Enum.Parse<SimulationSpeed>(command.Speed, ignoreCase: true),
                command.StandId,
                command.RotationId,
                command.DeltaMinutes,
                command.UseDeepCascade,
                command.FlightNumbers,
                command.RequestId)),
            dto.Metadata is null
                ? null
                : new ReplaySessionMetadata(
                    dto.Metadata.Version,
                    dto.Metadata.ScenePath));
    }

    private void Persist()
    {
        var dto = new ReplaySessionDto
        {
            Seed = _seed,
            ScenarioPath = _scenarioPath,
            Speed = _speed.ToString(),
            Metadata = _metadata is null
                ? null
                : new ReplaySessionMetadataDto
                {
                    Version = _metadata.Version,
                    ScenePath = _metadata.ScenePath,
                },
            Commands = _commands.Select(command => new ReplayCommandDto
            {
                Time = FormatTime(command.Time),
                CommandType = command.CommandType.ToString(),
                FlightNumber = command.FlightNumber,
                NewSlotTime = command.NewSlotTime.HasValue ? FormatTime(command.NewSlotTime.Value) : null,
                Speed = command.Speed?.ToString(),
                StandId = command.StandId,
                RotationId = command.RotationId,
                DeltaMinutes = command.DeltaMinutes,
                UseDeepCascade = command.UseDeepCascade,
                FlightNumbers = command.FlightNumbers.ToList(),
                RequestId = command.RequestId,
            }).ToList(),
        };

        File.WriteAllText(_replayPath, JsonSerializer.Serialize(dto, new JsonSerializerOptions
        {
            WriteIndented = true,
        }));
    }

    private static string FormatTime(TimeSpan value)
    {
        return value.ToString(@"hh\:mm\:ss");
    }

    private static TimeSpan ParseTime(string value)
    {
        return TimeSpan.ParseExact(value, @"hh\:mm\:ss", null);
    }

    private sealed class ReplaySessionDto
    {
        public int Seed { get; set; }

        public string ScenarioPath { get; set; } = string.Empty;

        public string Speed { get; set; } = string.Empty;

        public ReplaySessionMetadataDto? Metadata { get; set; }

        public List<ReplayCommandDto> Commands { get; set; } = new();
    }

    private sealed class ReplaySessionMetadataDto
    {
        public string? Version { get; set; }

        public string? ScenePath { get; set; }
    }

    private sealed class ReplayCommandDto
    {
        public string Time { get; set; } = string.Empty;

        public string CommandType { get; set; } = string.Empty;

        public string? FlightNumber { get; set; }

        public string? NewSlotTime { get; set; }

        public string? Speed { get; set; }

        public string? StandId { get; set; }

        public string? RotationId { get; set; }

        public int? DeltaMinutes { get; set; }

        public bool UseDeepCascade { get; set; }

        public List<string> FlightNumbers { get; set; } = new();

        public string? RequestId { get; set; }
    }
}
