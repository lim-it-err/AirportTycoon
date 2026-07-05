using AirportTycoon.Core.Logging;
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

    [Fact]
    public void StandReassignReplaySequenceKeepsTowerTrackerStable()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "AirportTycoon-GameSessionTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        try
        {
            var repositoryRoot = FindRepositoryRoot();
            var options = new GameSimulationSessionOptions(
                scenarioPath: Path.Combine(repositoryRoot, "data", "scenarios", "gmp-day1.json"),
                simLogPath: Path.Combine(tempRoot, "sim.jsonl"),
                replayPath: Path.Combine(tempRoot, "replay.json"),
                scenePath: "res://Main.tscn",
                version: "0.3.0-dev",
                seed: 20260705,
                initialSpeed: SimulationSpeed.OneX,
                allowLegacyPostOccupancyStandReassign: true);

            using var session = new GameSimulationSession(options);
            var layout = AirportLayoutLoader.Load(Path.Combine(repositoryRoot, "data", "airports", "gmp-layout.json"), session.Scenario);
            var tracker = new TowerTrafficTracker(layout, session.Scenario);

            tracker.ApplyEvents(session.DrainNewRecords());
            AdvanceTo(session, tracker, new TimeSpan(6, 43, 0));
            Assert.True(session.ApplyStandReassign("OZ8902", "G3").Applied);
            tracker.ApplyEvents(session.DrainNewRecords());
            tracker.BuildViewState();

            AdvanceTo(session, tracker, new TimeSpan(6, 48, 0));
            Assert.True(session.ApplyStandReassign("OZ8902", "R1").Applied);
            tracker.ApplyEvents(session.DrainNewRecords());
            tracker.BuildViewState();

            AdvanceTo(session, tracker, new TimeSpan(6, 53, 0));
            Assert.True(session.ApplyStandReassign("OZ8902", "G3").Applied);
            tracker.ApplyEvents(session.DrainNewRecords());
            var viewState = tracker.BuildViewState();

            Assert.Contains(viewState.Stands, stand => stand.StandId == "G3" && stand.OccupiedFlightNumber == "OZ8902");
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
    public void CrashReportWriterWritesStackAndRecentSimEvents()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "AirportTycoon-CrashWriterTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        try
        {
            var records = new[]
            {
                new SimEventRecord(new TimeSpan(6, 43, 0), 51, "StandReleased", new[] { SimEventField.FromString("flight", "OZ8902") }),
                new SimEventRecord(new TimeSpan(6, 43, 0), 52, "StandAssigned", new[] { SimEventField.FromString("flight", "OZ8902"), SimEventField.FromString("stand", "G3") }),
            };

            var crashPath = CrashReportWriter.Write(tempRoot, "GameTests", new InvalidOperationException("toast overflow"), records);
            var text = File.ReadAllText(crashPath);

            Assert.Contains("context: GameTests", text);
            Assert.Contains("toast overflow", text);
            Assert.Contains("\"seq\":51", text);
            Assert.Contains("\"type\":\"StandAssigned\"", text);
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

    private static void AdvanceTo(GameSimulationSession session, TowerTrafficTracker tracker, TimeSpan targetTime)
    {
        while (session.CurrentTime < targetTime && !session.IsComplete)
        {
            session.AdvanceFrame(1.0d);
            tracker.ApplyEvents(session.DrainNewRecords());
            tracker.Advance(1.0d, session.CurrentSpeed);
        }
    }
}
