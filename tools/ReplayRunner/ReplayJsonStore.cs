using System.Text.Json;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;

namespace ReplayRunner;

public sealed class ReplayJsonStore : IReplayCommandSink
{
    private readonly string _replayPath;
    private readonly int _seed;
    private readonly string _scenarioPath;
    private readonly SimulationSpeed _speed;
    private readonly List<ReplayCommand> _commands = new();

    public ReplayJsonStore(string replayPath, int seed, string scenarioPath, SimulationSpeed speed)
    {
        _replayPath = replayPath ?? throw new ArgumentNullException(nameof(replayPath));
        _seed = seed;
        _scenarioPath = scenarioPath ?? throw new ArgumentNullException(nameof(scenarioPath));
        _speed = speed;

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
                string.IsNullOrWhiteSpace(command.NewSlotTime) ? null : ParseTime(command.NewSlotTime))));
    }

    private void Persist()
    {
        var dto = new ReplaySessionDto
        {
            Seed = _seed,
            ScenarioPath = _scenarioPath,
            Speed = _speed.ToString(),
            Commands = _commands.Select(command => new ReplayCommandDto
            {
                Time = FormatTime(command.Time),
                CommandType = command.CommandType.ToString(),
                FlightNumber = command.FlightNumber,
                NewSlotTime = command.NewSlotTime.HasValue ? FormatTime(command.NewSlotTime.Value) : null,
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

        public List<ReplayCommandDto> Commands { get; set; } = new();
    }

    private sealed class ReplayCommandDto
    {
        public string Time { get; set; } = string.Empty;

        public string CommandType { get; set; } = string.Empty;

        public string FlightNumber { get; set; } = string.Empty;

        public string? NewSlotTime { get; set; }
    }
}
