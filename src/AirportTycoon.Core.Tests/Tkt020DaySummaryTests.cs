using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using ReplayRunner;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt020DaySummaryTests
{
    [Fact]
    public void AggregatorCalculatesDayMetricsFromJsonLinesOnly()
    {
        var lines = new[]
        {
            "{\"t\":\"06:00:00\",\"seq\":1,\"type\":\"SlotAssigned\",\"flight\":\"KE1002\",\"runway\":\"RWY07\",\"slot\":\"06:40\",\"operation\":\"Departure\"}",
            "{\"t\":\"06:00:00\",\"seq\":2,\"type\":\"SlotAssigned\",\"flight\":\"7C2002\",\"runway\":\"RWY07\",\"slot\":\"07:00\",\"operation\":\"Departure\"}",
            "{\"t\":\"06:20:00\",\"seq\":3,\"type\":\"SlotReassigned\",\"flight\":\"KE1002\",\"runway\":\"RWY07\",\"slot\":\"06:35\",\"savedDelayMin\":12}",
            "{\"t\":\"06:48:00\",\"seq\":4,\"type\":\"AircraftDeparted\",\"flight\":\"KE1002\",\"aircraft\":\"HL1\",\"runway\":\"RWY07\",\"slot\":\"06:35\"}",
            "{\"t\":\"07:25:00\",\"seq\":5,\"type\":\"AircraftDeparted\",\"flight\":\"7C2002\",\"aircraft\":\"HL2\",\"runway\":\"RWY07\",\"slot\":\"07:00\"}",
            "{\"t\":\"07:25:00\",\"seq\":6,\"type\":\"SatisfactionChanged\",\"flight\":\"KE1002\",\"passengers\":100,\"score\":91,\"delayMin\":8,\"delayPenalty\":2,\"onboardWaitMin\":0,\"onboardWaitPenalty\":0,\"remotePenalty\":0,\"standType\":\"none\"}",
            "{\"t\":\"07:25:00\",\"seq\":7,\"type\":\"SatisfactionChanged\",\"flight\":\"7C2002\",\"passengers\":100,\"score\":70,\"delayMin\":25,\"delayPenalty\":5,\"onboardWaitMin\":0,\"onboardWaitPenalty\":0,\"remotePenalty\":0,\"standType\":\"none\"}",
            "{\"t\":\"07:30:00\",\"seq\":8,\"type\":\"TurnAroundWarning\",\"level\":\"WARN\",\"departureFlight\":\"7C2002\",\"reason\":\"CurfewRisk\"}",
        };

        var summary = new DaySummaryAggregator().AggregateLines(lines);

        Assert.Equal(2, summary.DepartureCount);
        Assert.Equal(50, summary.OtpPercent);
        Assert.Equal(16.5d, summary.AverageDelayMinutes);
        Assert.Equal(25, summary.MaximumDelayMinutes);
        Assert.Equal(1, summary.CurfewViolationCount);
        Assert.Equal(81, summary.AverageSatisfaction);
        Assert.Equal(1, summary.ReassignmentCount);
        Assert.Equal(12, summary.SavedDelayMinutes);
        Assert.Contains(summary.Airlines, airline => airline.AirlineCode == "KE" && airline.Band == "만족");
        Assert.Contains(summary.Airlines, airline => airline.AirlineCode == "7C" && airline.Band == "보통");
    }

    [Fact]
    public void ReplaySummaryMatchesOriginalSummary()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "AirportTycoon-Tkt020Summary", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        try
        {
            var options = new GameSimulationSessionOptions(
                scenarioPath: Path.Combine(FindRepositoryRoot(), "data", "scenarios", "m0-basic.json"),
                simLogPath: Path.Combine(tempRoot, "sim.jsonl"),
                replayPath: Path.Combine(tempRoot, "replay.json"),
                scenePath: "res://Main.tscn",
                version: "0.4.0-dev",
                seed: 20260705,
                initialSpeed: SimulationSpeed.OneX);

            string simLogPath;
            string replayPath;
            using (var session = new GameSimulationSession(options))
            {
                session.SetSpeed(SimulationSpeed.SixteenX);
                var iterations = 0;
                while (!session.IsComplete && iterations < 160)
                {
                    session.AdvanceFrame(1.0d);
                    iterations++;
                }

                Assert.True(session.IsComplete);
                simLogPath = session.SimLogPath;
                replayPath = session.ReplayPath;
            }

            var replayedLogPath = new ReplayExecutionService().Run(replayPath);
            var aggregator = new DaySummaryAggregator();
            var original = aggregator.AggregateFile(simLogPath);
            var replayed = aggregator.AggregateFile(replayedLogPath);

            Assert.Equal(original.OtpPercent, replayed.OtpPercent);
            Assert.Equal(original.AverageDelayMinutes, replayed.AverageDelayMinutes);
            Assert.Equal(original.MaximumDelayMinutes, replayed.MaximumDelayMinutes);
            Assert.Equal(original.AverageSatisfaction, replayed.AverageSatisfaction);
            Assert.Equal(original.Revenue, replayed.Revenue);
            Assert.Equal(original.ReputationScore, replayed.ReputationScore);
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
