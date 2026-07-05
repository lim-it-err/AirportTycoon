using AirportTycoon.Core.Build;
using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Simulation;
using Godot;

namespace AirportTycoon.Game.Scripts;

public partial class Main : Control
{
    public override void _Ready()
    {
        var label = GetNode<Label>("MarginContainer/VersionLabel");
        var projectRoot = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", ".."));
        var version = VersionFileReader.ReadVersion(projectRoot);
        label.Text = $"v{version}";
        var window = GetWindow();
        window.Title = $"Airport Tycoon v{version}";
        GD.Print(window.Title);

        var sessionId = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
        var logRoot = Path.Combine(projectRoot, "logs");
        var simLogPath = SessionLogPaths.GetSimLogPath(logRoot, sessionId);

        using var sink = new JsonLinesSimEventSink(simLogPath);
        sink.Emit(new SimEvent(
            TimeSpan.FromHours(6),
            "SessionStarted",
            new[]
            {
                SimEventField.FromValue("version", version),
                SimEventField.FromValue("scene", SceneFilePath),
            }));

        sink.Emit(new SimEvent(
            TimeSpan.FromHours(6),
            "GameBooted",
            new[]
            {
                SimEventField.FromValue("version", version),
                SimEventField.FromValue("scene", SceneFilePath),
            }));

        var simulation = new DummySimulation(
            new ManualSimClock(TimeSpan.FromHours(6)),
            new SeededRng(20260705),
            sink);

        simulation.Run(3);
    }
}
