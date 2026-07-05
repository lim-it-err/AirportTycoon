using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using ReplayRunner;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class GameSimulationSessionTests
{
    [Fact]
    public void GameSessionReplayReproducesIdenticalSimEventStreamAcrossSpeedChanges()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "AirportTycoon-GameSessionTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        try
        {
            var options = new GameSimulationSessionOptions(
                scenarioPath: Path.Combine(FindRepositoryRoot(), "data", "scenarios", "m0-basic.json"),
                simLogPath: Path.Combine(tempRoot, "sim.jsonl"),
                replayPath: Path.Combine(tempRoot, "replay.json"),
                scenePath: "res://Main.tscn",
                version: "0.1.0",
                seed: 20260705,
                initialSpeed: SimulationSpeed.OneX);

            string simLogPath;
            string replayPath;

            using (var session = new GameSimulationSession(options))
            {
                session.AdvanceFrame(2.0d);
                session.SetSpeed(SimulationSpeed.FourX);
                session.AdvanceFrame(2.0d);
                session.SetSpeed(SimulationSpeed.SixteenX);

                var iterations = 0;
                while (!session.IsComplete && iterations < 120)
                {
                    session.AdvanceFrame(1.0d);
                    iterations++;
                }

                Assert.True(session.IsComplete);
                Assert.True(File.Exists(session.ReplayPath));
                simLogPath = session.SimLogPath;
                replayPath = session.ReplayPath;
            }

            var replayJson = File.ReadAllText(replayPath);
            Assert.Contains("\"CommandType\": \"SetSpeed\"", replayJson);

            var replayedLogPath = new ReplayExecutionService().Run(replayPath);
            Assert.Equal(File.ReadAllLines(simLogPath), File.ReadAllLines(replayedLogPath));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ManualReassignIsRecordedAndReplayedIdentically()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "AirportTycoon-GameSessionTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        try
        {
            var options = new GameSimulationSessionOptions(
                scenarioPath: Path.Combine(FindRepositoryRoot(), "data", "scenarios", "m0-basic.json"),
                simLogPath: Path.Combine(tempRoot, "sim.jsonl"),
                replayPath: Path.Combine(tempRoot, "replay.json"),
                scenePath: "res://Main.tscn",
                version: "0.2.0-dev",
                seed: 20260705,
                initialSpeed: SimulationSpeed.OneX);

            string simLogPath;
            string replayPath;

            using (var session = new GameSimulationSession(options))
            {
                var previews = session.BuildSlotPreviewMap("AT1002");
                var currentSlot = session.GetBoardSnapshot().Flights.Single(flight => flight.FlightNumber == "AT1002").SlotTime;
                var target = previews.First(preview => preview.CanApply && preview.SlotTime != currentSlot);
                Assert.True(target.CanApply);

                var result = session.ApplyReassign("AT1002", target.SlotTime);
                Assert.True(result.Applied);
                session.SetSpeed(SimulationSpeed.SixteenX);

                var iterations = 0;
                while (!session.IsComplete && iterations < 120)
                {
                    session.AdvanceFrame(1.0d);
                    iterations++;
                }

                Assert.True(session.IsComplete);
                simLogPath = session.SimLogPath;
                replayPath = session.ReplayPath;
            }

            var replayJson = File.ReadAllText(replayPath);
            Assert.Contains("\"CommandType\": \"ReassignSlot\"", replayJson);
            Assert.Contains("\"FlightNumber\": \"AT1002\"", replayJson);
            Assert.Contains("\"NewSlotTime\":", replayJson);

            var replayedLogPath = new ReplayExecutionService().Run(replayPath);
            Assert.Equal(File.ReadAllLines(simLogPath), File.ReadAllLines(replayedLogPath));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AirportTycoon.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("저장소 루트를 찾지 못했습니다.");
    }
}
