using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using ReplayRunner;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt023RecoveryQueueTests
{
    [Fact]
    public void RuntimeRecoveryQueueDetectsBacklogAndSortsDecisionMaterial()
    {
        using var temp = new TempWorkspace();
        var scenarioPath = temp.WriteScenario(CreateRecoveryScenarioJson());
        using var session = CreateSession(temp, scenarioPath);

        AdvanceMinutes(session, 39);

        var queue = session.BuildRecoveryQueue();

        Assert.True(queue.IsActive);
        Assert.Equal(0, queue.AvailableSlotsNextThirtyMinutes);
        Assert.Equal(new[] { "QF2322", "QF2312", "QF2302" }, queue.Items.Select(item => item.FlightNumber).ToArray());
        Assert.All(queue.Items, item => Assert.True(item.CurfewRemainingMinutes > 0));
    }

    [Fact]
    public void CaptureScenarioShowsActiveRecoveryQueue()
    {
        using var temp = new TempWorkspace();
        var scenarioPath = Path.Combine(FindRepositoryRoot(), "data", "scenarios", "tkt-023-recovery-queue.json");
        using var session = CreateSession(temp, scenarioPath);

        AdvanceMinutes(session, 54);

        var queue = session.BuildRecoveryQueue();

        Assert.True(queue.IsActive);
        Assert.Equal(5, queue.Items.Count);
    }

    [Fact]
    public void ConfirmRecoveryQueueAssignsOrderedFlightsToNextOpenSlots()
    {
        var sink = new InMemorySimEventSink();
        var scenario = CreateRecoveryScenario();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(2301), scenario, sink);

        AdvanceMinutes(simulation, 39);
        var result = simulation.ConfirmRecoveryQueue(new[] { "QF2312", "QF2302", "QF2322" });

        Assert.True(result.Applied, result.RejectionReason);
        Assert.Equal(new[] { "QF2312", "QF2302", "QF2322" }, result.Assignments.Select(item => item.FlightNumber).ToArray());
        Assert.Equal(new[] { TimeSpan.FromHours(6) + TimeSpan.FromMinutes(50), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(55), TimeSpan.FromHours(7) }, result.Assignments.Select(item => item.AssignedSlot).ToArray());
        Assert.Contains(sink.Records, record => record.Type == "RecoveryQueueConfirmed" && GetField(record, "flights") == "QF2312,QF2302,QF2322");
    }

    [Fact]
    public void ConfirmRecoveryQueueRecordsOrderedFlightsAndReplays()
    {
        using var temp = new TempWorkspace();
        var scenarioPath = temp.WriteScenario(CreateRecoveryScenarioJson());
        using (var session = CreateSession(temp, scenarioPath))
        {
            AdvanceMinutes(session, 39);

            var result = session.ConfirmRecoveryQueue(new[] { "QF2302", "QF2312", "QF2322" });

            Assert.True(result.Applied, result.RejectionReason);
            Assert.Equal(3, result.Assignments.Count);
            Assert.Equal(TimeSpan.FromHours(6) + TimeSpan.FromMinutes(50), result.Assignments[0].AssignedSlot);
            Assert.Equal("QF2302", result.Assignments[0].FlightNumber);
        }

        var replayJson = File.ReadAllText(Path.Combine(temp.Root, "replay.json"));
        Assert.Contains("\"CommandType\": \"ConfirmRecoveryQueue\"", replayJson);
        Assert.Contains("\"QF2302\"", replayJson);
        Assert.Contains("\"QF2312\"", replayJson);
        Assert.Contains("\"QF2322\"", replayJson);

        var replayedLogPath = new ReplayExecutionService().Run(Path.Combine(temp.Root, "replay.json"));
        var replayedLines = File.ReadAllLines(replayedLogPath);
        Assert.Contains(replayedLines, line => line.Contains("\"type\":\"RecoveryQueueConfirmed\"") && line.Contains("\"flights\":\"QF2302,QF2312,QF2322\""));
    }

    private static GameSimulationSession CreateSession(TempWorkspace temp, string scenarioPath)
    {
        return new GameSimulationSession(new GameSimulationSessionOptions(
            scenarioPath,
            Path.Combine(temp.Root, "sim.jsonl"),
            Path.Combine(temp.Root, "replay.json"),
            "res://Main.tscn",
            "0.5.0-dev",
            seed: 2301,
            initialSpeed: SimulationSpeed.OneX));
    }

    private static void AdvanceMinutes(GameSimulationSession session, int minutes)
    {
        for (var i = 0; i < minutes; i++)
        {
            session.AdvanceFrame(1.0d);
            _ = session.DrainNewRecords();
        }
    }

    private static void AdvanceMinutes(M0Simulation simulation, int minutes)
    {
        for (var i = 0; i < minutes; i++)
        {
            simulation.AdvanceOneTick(SimulationSpeed.OneX);
        }
    }

    private static AirportScenario CreateRecoveryScenario()
    {
        return new AirportScenario(
            "recovery-queue-test",
            "RWY14R",
            TimeSpan.FromHours(5) + TimeSpan.FromMinutes(40),
            TimeSpan.FromHours(7) + TimeSpan.FromMinutes(20),
            CreateRecoveryRotations(),
            runwayClosures: new[]
            {
                new RunwayClosureWindow(TimeSpan.FromHours(6), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(20), "Drone", diversionAfterMinutes: 45),
            });
    }

    private static IReadOnlyList<FlightRotationPlan> CreateRecoveryRotations()
    {
        return new[]
        {
            new FlightRotationPlan("ROT-Q-2300", "HLQ2300", "QF2301", "QF2302", TimeSpan.FromHours(5) + TimeSpan.FromMinutes(40), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(5), 5),
            new FlightRotationPlan("ROT-Q-2310", "HLQ2310", "QF2311", "QF2312", TimeSpan.FromHours(5) + TimeSpan.FromMinutes(45), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(10), 5),
            new FlightRotationPlan("ROT-Q-2320", "HLQ2320", "QF2321", "QF2322", TimeSpan.FromHours(5) + TimeSpan.FromMinutes(50), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(15), 5),
            new FlightRotationPlan("ROT-F-2330", "HLF2330", "KE2331", "KE2332", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(25), TimeSpan.FromHours(7) + TimeSpan.FromMinutes(5), 30),
            new FlightRotationPlan("ROT-F-2340", "HLF2340", "KE2341", "KE2342", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(30), TimeSpan.FromHours(7) + TimeSpan.FromMinutes(10), 30),
            new FlightRotationPlan("ROT-F-2350", "HLF2350", "KE2351", "KE2352", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(35), TimeSpan.FromHours(7) + TimeSpan.FromMinutes(15), 30),
            new FlightRotationPlan("ROT-F-2360", "HLF2360", "KE2361", "KE2362", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(40), TimeSpan.FromHours(7) + TimeSpan.FromMinutes(20), 30),
            new FlightRotationPlan("ROT-F-2370", "HLF2370", "KE2371", "KE2372", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(45), null, 30),
        };
    }

    private static string CreateRecoveryScenarioJson()
    {
        return """
        {
          "scenarioId": "recovery-queue-test",
          "runwayId": "RWY14R",
          "startTime": "05:40",
          "endTime": "07:20",
          "runwayClosures": [
            { "startTime": "06:00", "endTime": "06:20", "reason": "Drone", "diversionAfterMinutes": 45 }
          ],
          "rotations": [
            { "rotationId": "ROT-Q-2300", "aircraftId": "HLQ2300", "arrivalFlightNumber": "QF2301", "departureFlightNumber": "QF2302", "arrivalSlotTime": "05:40", "departureSlotTime": "06:05", "minimumTurnaroundMinutes": 5 },
            { "rotationId": "ROT-Q-2310", "aircraftId": "HLQ2310", "arrivalFlightNumber": "QF2311", "departureFlightNumber": "QF2312", "arrivalSlotTime": "05:45", "departureSlotTime": "06:10", "minimumTurnaroundMinutes": 5 },
            { "rotationId": "ROT-Q-2320", "aircraftId": "HLQ2320", "arrivalFlightNumber": "QF2321", "departureFlightNumber": "QF2322", "arrivalSlotTime": "05:50", "departureSlotTime": "06:15", "minimumTurnaroundMinutes": 5 },
            { "rotationId": "ROT-F-2330", "aircraftId": "HLF2330", "arrivalFlightNumber": "KE2331", "departureFlightNumber": "KE2332", "arrivalSlotTime": "06:25", "departureSlotTime": "07:05", "minimumTurnaroundMinutes": 30 },
            { "rotationId": "ROT-F-2340", "aircraftId": "HLF2340", "arrivalFlightNumber": "KE2341", "departureFlightNumber": "KE2342", "arrivalSlotTime": "06:30", "departureSlotTime": "07:10", "minimumTurnaroundMinutes": 30 },
            { "rotationId": "ROT-F-2350", "aircraftId": "HLF2350", "arrivalFlightNumber": "KE2351", "departureFlightNumber": "KE2352", "arrivalSlotTime": "06:35", "departureSlotTime": "07:15", "minimumTurnaroundMinutes": 30 },
            { "rotationId": "ROT-F-2360", "aircraftId": "HLF2360", "arrivalFlightNumber": "KE2361", "departureFlightNumber": "KE2362", "arrivalSlotTime": "06:40", "departureSlotTime": "07:20", "minimumTurnaroundMinutes": 30 },
            { "rotationId": "ROT-F-2370", "aircraftId": "HLF2370", "arrivalFlightNumber": "KE2371", "departureFlightNumber": "KE2372", "arrivalSlotTime": "06:45", "minimumTurnaroundMinutes": 30 }
          ]
        }
        """;
    }

    private static string? GetField(SimEventRecord record, string name)
    {
        return record.Fields.FirstOrDefault(field => string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase))?.ToDisplayString();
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

    private sealed class TempWorkspace : IDisposable
    {
        public TempWorkspace()
        {
            Root = Path.Combine(Path.GetTempPath(), "airporttycoon-tkt023-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
        }

        public string Root { get; }

        public string WriteScenario(string json)
        {
            var path = Path.Combine(Root, "scenario.json");
            File.WriteAllText(path, json);
            return path;
        }

        public void Dispose()
        {
            if (Directory.Exists(Root))
            {
                Directory.Delete(Root, recursive: true);
            }
        }
    }
}
