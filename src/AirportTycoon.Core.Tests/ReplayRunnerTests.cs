using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;
using ReplayRunner;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class ReplayRunnerTests
{
    [Fact]
    public void RecordedReplayReproducesIdenticalSimEventStream()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "AirportTycoon-ReplayTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        try
        {
            var scenarioPath = Path.Combine(tempRoot, "scenario.json");
            File.WriteAllText(scenarioPath, """
            {
              "scenarioId": "replay-test",
              "runwayId": "RWY07",
              "startTime": "06:00",
              "endTime": "08:00",
              "rotations": [
                { "rotationId": "ROT-901", "aircraftId": "HL9001", "arrivalFlightNumber": "AT9001", "departureFlightNumber": "AT9002", "arrivalSlotTime": "06:00", "departureSlotTime": "06:45", "minimumTurnaroundMinutes": 35, "lateInboundTriggerTime": "06:10", "lateInboundDelayMinutes": 10, "lateInboundReason": "LateInbound" }
              ]
            }
            """);

            var replayPath = Path.Combine(tempRoot, "replay.json");
            var originalLogPath = Path.Combine(tempRoot, "sim.jsonl");
            const int seed = 20260705;

            using (var sink = new JsonLinesSimEventSink(originalLogPath))
            {
                var replayStore = new ReplayJsonStore(replayPath, seed, scenarioPath, SimulationSpeed.OneX);
                var scenario = ReplayScenarioLoader.Load(scenarioPath);
                var simulation = new M0Simulation(
                    new ManualSimClock(scenario.StartTime),
                    new SeededRng(seed),
                    scenario,
                    sink,
                    replayStore);

                simulation.AdvanceBy(TimeSpan.FromMinutes(10));
                simulation.ReassignSlot("AT9002", TimeSpan.FromHours(7));
                simulation.Run(SimulationSpeed.OneX);
            }

            var replayedLogPath = new ReplayExecutionService().Run(replayPath);
            var originalLines = File.ReadAllLines(originalLogPath);
            var replayedLines = File.ReadAllLines(replayedLogPath);

            Assert.Equal(originalLines, replayedLines);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }
}
