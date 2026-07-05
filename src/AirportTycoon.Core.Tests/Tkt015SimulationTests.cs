using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using ReplayRunner;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt015SimulationTests
{
    [Fact]
    public void PlannedStandAssignmentsAreEmittedAtSessionStart()
    {
        var scenario = new AirportScenario(
            "planned-stands",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(9),
            new[]
            {
                new FlightRotationPlan("ROT-100", "HL1001", "AT1001", "AT1002", TimeSpan.FromHours(6), TimeSpan.FromHours(6.5), 35, aircraftTypeId: "B738"),
                new FlightRotationPlan("ROT-101", "HL1002", "AT1011", "AT1012", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(10), TimeSpan.FromHours(7), 35, aircraftTypeId: "B738"),
            },
            new[]
            {
                new StandDefinition("G1", StandType.ContactSingle),
                new StandDefinition("G2", StandType.ContactSingle),
            },
            new[]
            {
                new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35),
            });

        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(17), scenario, sink);
        simulation.StartSession(SimulationSpeed.OneX);

        Assert.Equal(2, sink.Records.Count(record =>
            record.Type == "StandAssigned" &&
            record.Time == scenario.StartTime &&
            record.Fields.Any(field => field.Name == "mode" && field.ToDisplayString() == "Planned")));
    }

    [Fact]
    public void BoardSnapshotShowsPlannedStandBlocksBeforeOccupancyStarts()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "AirportTycoon-Tkt015PlannedBoard", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        try
        {
            var scenarioPath = WriteSimpleScenario(tempRoot, """
            {
              "scenarioId": "planned-board",
              "runwayId": "RWY07",
              "startTime": "06:00",
              "endTime": "08:00",
              "stands": [
                { "standId": "G1", "type": "contact-single" },
                { "standId": "G2", "type": "contact-single" }
              ],
              "rotations": [
                { "rotationId": "ROT-110", "aircraftId": "HL1101", "aircraftType": "B738", "arrivalFlightNumber": "AT1101", "departureFlightNumber": "AT1102", "arrivalSlotTime": "06:20", "departureSlotTime": "07:00", "minimumTurnaroundMinutes": 35 }
              ]
            }
            """);

            using var session = new GameSimulationSession(new GameSimulationSessionOptions(
                scenarioPath,
                Path.Combine(tempRoot, "sim.jsonl"),
                Path.Combine(tempRoot, "replay.json"),
                "res://Main.tscn",
                "0.4.0-dev",
                20260705,
                SimulationSpeed.OneX));

            var snapshot = session.GetBoardSnapshot();

            Assert.Contains(snapshot.StandAllocations, allocation =>
                allocation.StandId == "G1" &&
                allocation.DepartureFlightNumber == "AT1102" &&
                allocation.OccupiedFromTime == TimeSpan.FromHours(6.0d + (20.0d / 60.0d)) &&
                !allocation.IsLocked);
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
    public void StartedStandCannotBeReassigned()
    {
        var scenario = new AirportScenario(
            "started-stand-lock",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(9),
            new[]
            {
                new FlightRotationPlan("ROT-200", "HL2001", "AT2001", "AT2002", TimeSpan.FromHours(6), TimeSpan.FromHours(7), 35, aircraftTypeId: "B738"),
            },
            new[]
            {
                new StandDefinition("G1", StandType.ContactSingle),
                new StandDefinition("G2", StandType.ContactSingle),
            },
            new[]
            {
                new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35),
            });

        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(19), scenario, sink);
        simulation.StartSession(SimulationSpeed.OneX);

        var result = simulation.ReassignStand("AT2002", "G2");

        Assert.False(result.Applied);
        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"StandReassignRejected\"") && line.Contains("\"reason\":\"AlreadyOccupied\""));
    }

    [Fact]
    public void TaxiHoldFlightCanStillBeAssignedToAnotherStand()
    {
        var scenario = new AirportScenario(
            "taxi-hold-stand-reassign",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(9),
            new[]
            {
                new FlightRotationPlan("ROT-210", "HL2101", "AT2101", "AT2102", TimeSpan.FromHours(6), TimeSpan.FromHours(6.5), 35, aircraftTypeId: "B738"),
                new FlightRotationPlan("ROT-211", "HL2102", "AT2111", "AT2112", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(5), TimeSpan.FromHours(7), 35, aircraftTypeId: "B738"),
            },
            new[]
            {
                new StandDefinition("G1", StandType.ContactSingle),
                new StandDefinition("R1", StandType.Remote),
            },
            new[]
            {
                new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35),
            });

        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(23), scenario, sink);

        simulation.AdvanceBy(TimeSpan.FromMinutes(6));
        var result = simulation.ReassignStand("AT2112", "R1");
        var snapshot = simulation.GetBoardSnapshot();

        Assert.True(result.Applied);
        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"TaxiHold\"") && line.Contains("\"flight\":\"AT2111\"") && line.Contains("\"reason\":\"NoGateAvailable\""));
        Assert.Contains(snapshot.StandAllocations, allocation => allocation.StandId == "R1" && allocation.DepartureFlightNumber == "AT2112" && allocation.IsLocked);
        Assert.DoesNotContain(snapshot.WaitingFlights, flight => flight.ArrivalFlightNumber == "AT2111");
    }

    [Fact]
    public void PreArrivalStandReassignRemainsReplayDeterministic()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "AirportTycoon-Tkt015Replay", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        try
        {
            var scenarioPath = WriteSimpleScenario(tempRoot, """
            {
              "scenarioId": "prearrival-reassign",
              "runwayId": "RWY07",
              "startTime": "06:00",
              "endTime": "08:00",
              "stands": [
                { "standId": "G1", "type": "contact-single" },
                { "standId": "G2", "type": "contact-single" }
              ],
              "rotations": [
                { "rotationId": "ROT-301", "aircraftId": "HL3001", "aircraftType": "B738", "arrivalFlightNumber": "AT3001", "departureFlightNumber": "AT3002", "arrivalSlotTime": "06:20", "departureSlotTime": "07:00", "minimumTurnaroundMinutes": 35 }
              ]
            }
            """);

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
                session.AdvanceFrame(1.0d);
                var result = session.ApplyStandReassign("AT3002", "G2");
                Assert.True(result.Applied);

                while (!session.IsComplete)
                {
                    session.AdvanceFrame(1.0d);
                }

                simLogPath = session.SimLogPath;
                replayPath = session.ReplayPath;
            }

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
    public void BoardSnapshotMarksStartedStandBlocksAsLocked()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "AirportTycoon-Tkt015Board", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        try
        {
            var scenarioPath = WriteSimpleScenario(tempRoot, """
            {
              "scenarioId": "board-lock",
              "runwayId": "RWY07",
              "startTime": "06:00",
              "endTime": "08:00",
              "stands": [
                { "standId": "G1", "type": "contact-single" },
                { "standId": "G2", "type": "contact-single" }
              ],
              "rotations": [
                { "rotationId": "ROT-401", "aircraftId": "HL4001", "aircraftType": "B738", "arrivalFlightNumber": "AT4001", "departureFlightNumber": "AT4002", "arrivalSlotTime": "06:00", "departureSlotTime": "06:50", "minimumTurnaroundMinutes": 35 }
              ]
            }
            """);

            using var session = new GameSimulationSession(new GameSimulationSessionOptions(
                scenarioPath,
                Path.Combine(tempRoot, "sim.jsonl"),
                Path.Combine(tempRoot, "replay.json"),
                "res://Main.tscn",
                "0.4.0-dev",
                20260705,
                SimulationSpeed.OneX));

            var snapshot = session.GetBoardSnapshot();

            Assert.Contains(snapshot.StandAllocations, allocation => allocation.StandId == "G1" && allocation.DepartureFlightNumber == "AT4002" && allocation.IsLocked);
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
    public void LegacyReplayStillReproducesPostOccupancyStandReassign()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "AirportTycoon-Tkt015LegacyReplay", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        try
        {
            var scenarioPath = WriteSimpleScenario(tempRoot, """
            {
              "scenarioId": "legacy-stand-replay",
              "runwayId": "RWY07",
              "startTime": "06:00",
              "endTime": "08:00",
              "stands": [
                { "standId": "G1", "type": "contact-single" },
                { "standId": "G2", "type": "contact-single" }
              ],
              "rotations": [
                { "rotationId": "ROT-501", "aircraftId": "HL5001", "aircraftType": "B738", "arrivalFlightNumber": "AT5001", "departureFlightNumber": "AT5002", "arrivalSlotTime": "06:00", "departureSlotTime": "06:50", "minimumTurnaroundMinutes": 35 }
              ]
            }
            """);

            var options = new GameSimulationSessionOptions(
                scenarioPath,
                Path.Combine(tempRoot, "sim.jsonl"),
                Path.Combine(tempRoot, "replay.json"),
                "res://Main.tscn",
                "0.3.0-dev",
                20260705,
                SimulationSpeed.OneX,
                allowLegacyPostOccupancyStandReassign: true);

            string simLogPath;
            string replayPath;

            using (var session = new GameSimulationSession(options))
            {
                session.AdvanceFrame(1.0d);
                Assert.True(session.ApplyStandReassign("AT5002", "G2").Applied);

                while (!session.IsComplete)
                {
                    session.AdvanceFrame(1.0d);
                }

                simLogPath = session.SimLogPath;
                replayPath = session.ReplayPath;
            }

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

    private static string WriteSimpleScenario(string tempRoot, string scenarioJson)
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

        var scenarioPath = Path.Combine(scenariosRoot, "scenario.json");
        File.WriteAllText(scenarioPath, scenarioJson);
        return scenarioPath;
    }
}
