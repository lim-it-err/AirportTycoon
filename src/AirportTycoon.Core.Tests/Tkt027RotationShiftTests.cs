using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using ReplayRunner;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt027RotationShiftTests
{
    [Fact]
    public void ShiftRotationMovesArrivalAndDepartureSlotsTogether()
    {
        var scenario = CreateScenario("shift-success");
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(2701), scenario, sink);

        var result = simulation.ShiftRotation("ROT-2701", 10);
        var snapshot = simulation.GetBoardSnapshot();

        Assert.True(result.Applied);
        Assert.Contains(snapshot.Flights, flight => flight.FlightNumber == "AT2701" && flight.SlotTime == TimeSpan.FromHours(6) + TimeSpan.FromMinutes(30));
        Assert.Contains(snapshot.Flights, flight => flight.FlightNumber == "AT2702" && flight.SlotTime == TimeSpan.FromHours(7) + TimeSpan.FromMinutes(10));
        Assert.Contains(sink.Records, record =>
            record.Type == "RotationShifted" &&
            GetField(record, "rotationId") == "ROT-2701" &&
            GetNumber(record, "deltaMinutes") == 10);
    }

    [Fact]
    public void ShiftRotationRejectsIfEitherDestinationSlotIsOccupied()
    {
        var scenario = CreateScenario("shift-slot-blocked", secondArrivalSlot: TimeSpan.FromHours(6) + TimeSpan.FromMinutes(30));
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(2702), scenario, new InMemorySimEventSink());

        var result = simulation.ShiftRotation("ROT-2701", 10);
        var snapshot = simulation.GetBoardSnapshot();

        Assert.False(result.Applied);
        Assert.Contains("도착 슬롯 목적지", result.RejectionReason);
        Assert.Contains(snapshot.Flights, flight => flight.FlightNumber == "AT2701" && flight.SlotTime == TimeSpan.FromHours(6) + TimeSpan.FromMinutes(20));
        Assert.Contains(snapshot.Flights, flight => flight.FlightNumber == "AT2702" && flight.SlotTime == TimeSpan.FromHours(7));
    }

    [Fact]
    public void ShiftRotationRejectsIfShiftedStandWindowOverlapsSameStand()
    {
        var scenario = new AirportScenario(
            "shift-stand-overlap",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(9),
            new[]
            {
                new FlightRotationPlan("ROT-2711", "HL2711", "AT2711", "AT2712", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(20), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(55), 35, aircraftTypeId: "B738"),
                new FlightRotationPlan("ROT-2712", "HL2712", "AT2721", "AT2722", TimeSpan.FromHours(7) + TimeSpan.FromMinutes(5), TimeSpan.FromHours(7) + TimeSpan.FromMinutes(45), 35, aircraftTypeId: "B738"),
            },
            new[] { new StandDefinition("G1", StandType.ContactSingle) },
            new[] { new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35) });
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(2703), scenario, new InMemorySimEventSink());

        var result = simulation.ShiftRotation("ROT-2711", 15);

        Assert.False(result.Applied);
        Assert.Equal("PlannedOverlap", result.RejectionReason);
    }

    [Fact]
    public void ShiftRotationRejectsArrivalBeforeCurrentTimeOrEta()
    {
        var scenario = CreateScenario("shift-arrival-lower-bound");
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(2704), scenario, new InMemorySimEventSink());

        var result = simulation.ShiftRotation("ROT-2701", -5);

        Assert.False(result.Applied);
        Assert.Contains("실제 ETA", result.RejectionReason);
    }

    [Fact]
    public void ArrivalSlotReassignRejectsSlotBeforeCurrentTimeOrEta()
    {
        var scenario = CreateScenario("arrival-reassign-lower-bound");
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(2706), scenario, new InMemorySimEventSink());

        var result = simulation.ReassignSlot("AT2701", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(15));

        Assert.False(result.Applied);
        Assert.Contains("실제 ETA", result.RejectionReason);
    }

    [Fact]
    public void ShiftRotationReplayReproducesSameLog()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "AirportTycoon-Tkt027Replay", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        try
        {
            var scenarioPath = WriteScenario(tempRoot);
            var options = new GameSimulationSessionOptions(
                scenarioPath,
                Path.Combine(tempRoot, "sim.jsonl"),
                Path.Combine(tempRoot, "replay.json"),
                "res://Main.tscn",
                "0.4.0-dev",
                20260705,
                SimulationSpeed.OneX);

            string simLogPath;
            string replayPath;
            using (var session = new GameSimulationSession(options))
            {
                var result = session.ApplyShiftRotation("ROT-2701", 10);
                Assert.True(result.Applied);
                while (!session.IsComplete)
                {
                    session.AdvanceFrame(1.0d);
                }

                simLogPath = session.SimLogPath;
                replayPath = session.ReplayPath;
            }

            var replayJson = File.ReadAllText(replayPath);
            Assert.Contains("\"CommandType\": \"ShiftRotation\"", replayJson);
            Assert.Contains("\"RotationId\": \"ROT-2701\"", replayJson);
            Assert.Contains("\"DeltaMinutes\": 10", replayJson);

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
    public void ShiftRotationRemainsDeterministic()
    {
        var first = RunShiftedScenario();
        var second = RunShiftedScenario();

        Assert.Equal(first, second);
    }

    private static string[] RunShiftedScenario()
    {
        var scenario = CreateScenario("shift-determinism");
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(2705), scenario, sink);
        Assert.True(simulation.ShiftRotation("ROT-2701", 10).Applied);
        simulation.Run(SimulationSpeed.OneX);
        return sink.JsonLines.ToArray();
    }

    private static AirportScenario CreateScenario(string scenarioId, TimeSpan? secondArrivalSlot = null)
    {
        return new AirportScenario(
            scenarioId,
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(9),
            new[]
            {
                new FlightRotationPlan("ROT-2701", "HL2701", "AT2701", "AT2702", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(20), TimeSpan.FromHours(7), 35, aircraftTypeId: "B738"),
                new FlightRotationPlan("ROT-2702", "HL2702", "AT2711", "AT2712", secondArrivalSlot ?? TimeSpan.FromHours(7) + TimeSpan.FromMinutes(30), TimeSpan.FromHours(8) + TimeSpan.FromMinutes(10), 35, aircraftTypeId: "B738"),
            },
            new[]
            {
                new StandDefinition("G1", StandType.ContactSingle),
                new StandDefinition("G2", StandType.ContactSingle),
            },
            new[] { new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35) });
    }

    private static string WriteScenario(string tempRoot)
    {
        var dataRoot = Path.Combine(tempRoot, "data");
        var scenariosRoot = Path.Combine(dataRoot, "scenarios");
        Directory.CreateDirectory(scenariosRoot);
        File.WriteAllText(Path.Combine(dataRoot, "aircraft-types.json"), """
        {
          "types": [
            { "typeId": "B738", "sizeClass": "narrow", "seats": 189, "baseTurnaroundMinutes": 35 }
          ]
        }
        """);

        var scenarioPath = Path.Combine(scenariosRoot, "shift-replay.json");
        File.WriteAllText(scenarioPath, """
        {
          "scenarioId": "shift-replay",
          "runwayId": "RWY07",
          "startTime": "06:00",
          "endTime": "09:00",
          "stands": [
            { "standId": "G1", "type": "contact-single" },
            { "standId": "G2", "type": "contact-single" }
          ],
          "rotations": [
            { "rotationId": "ROT-2701", "aircraftId": "HL2701", "aircraftType": "B738", "arrivalFlightNumber": "AT2701", "departureFlightNumber": "AT2702", "arrivalSlotTime": "06:20", "departureSlotTime": "07:00", "minimumTurnaroundMinutes": 35 },
            { "rotationId": "ROT-2702", "aircraftId": "HL2702", "aircraftType": "B738", "arrivalFlightNumber": "AT2711", "departureFlightNumber": "AT2712", "arrivalSlotTime": "07:30", "departureSlotTime": "08:10", "minimumTurnaroundMinutes": 35 }
          ]
        }
        """);
        return scenarioPath;
    }

    private static string? GetField(SimEventRecord record, string name)
    {
        return record.Fields.FirstOrDefault(field => field.Name == name)?.Value?.ToString();
    }

    private static int GetNumber(SimEventRecord record, string name)
    {
        var value = record.Fields.FirstOrDefault(field => field.Name == name)?.Value;
        return value is null ? 0 : Convert.ToInt32(value);
    }
}
