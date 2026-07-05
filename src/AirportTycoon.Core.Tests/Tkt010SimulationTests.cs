using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using ReplayRunner;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt010SimulationTests
{
    [Fact]
    public void GateShortageProducesTaxiHoldAndResolvesAfterStandRelease()
    {
        var scenario = new AirportScenario(
            "gate-shortage",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(9),
            new[]
            {
                new FlightRotationPlan("ROT-100", "HL1001", "AT1001", "AT1002", TimeSpan.FromHours(6), TimeSpan.FromHours(6.5), 35, aircraftTypeId: "B738"),
                new FlightRotationPlan("ROT-101", "HL1002", "AT1011", "AT1012", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(5), TimeSpan.FromHours(7.25), 35, aircraftTypeId: "B738"),
            },
            new[]
            {
                new StandDefinition("G1", StandType.ContactSingle),
            },
            new[]
            {
                new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35),
            });

        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(17), scenario, sink);

        simulation.Run(SimulationSpeed.OneX);

        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"TaxiHold\"") && line.Contains("\"flight\":\"AT1011\"") && line.Contains("\"reason\":\"NoGateAvailable\""));
        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"StandReleased\"") && line.Contains("\"departureFlight\":\"AT1002\"") && line.Contains("\"stand\":\"G1\""));
        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"StandAssigned\"") && line.Contains("\"arrivalFlight\":\"AT1011\"") && line.Contains("\"stand\":\"G1\""));
    }

    [Fact]
    public void WidebodyCompatibilityPenaltyDelaysDepartureReadyTime()
    {
        var scenario = new AirportScenario(
            "widebody-penalty",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(9),
            new[]
            {
                new FlightRotationPlan("ROT-200", "HL2001", "AT2001", "AT2002", TimeSpan.FromHours(6), TimeSpan.FromHours(7) + TimeSpan.FromMinutes(10), 60, aircraftTypeId: "B772"),
            },
            new[]
            {
                new StandDefinition("G1", StandType.ContactSingle),
            },
            new[]
            {
                new AircraftTypeDefinition("B772", AircraftSizeClass.Wide, 340, 60),
            });

        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(23), scenario, sink);

        simulation.Run(SimulationSpeed.OneX);

        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"StandAssigned\"") && line.Contains("\"stand\":\"G1\"") && line.Contains("\"penaltyMin\":15"));
        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"ReadyForDeparture\"") && line.Contains("\"t\":\"07:15:00\"") && line.Contains("\"penaltyMin\":15"));
        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"AircraftDeparted\"") && line.Contains("\"flight\":\"AT2002\"") && line.Contains("\"t\":\"07:15:00\""));
    }

    [Fact]
    public void OccupiedStandReassignIsRejectedAndEmitsErrorEvent()
    {
        var scenario = new AirportScenario(
            "occupied-stand",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(9),
            new[]
            {
                new FlightRotationPlan("ROT-300", "HL3001", "AT3001", "AT3002", TimeSpan.FromHours(6), TimeSpan.FromHours(7), 35, aircraftTypeId: "B738"),
                new FlightRotationPlan("ROT-301", "HL3002", "AT3011", "AT3012", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(5), TimeSpan.FromHours(7.5), 35, aircraftTypeId: "B738"),
            },
            new[]
            {
                new StandDefinition("G1", StandType.ContactSingle),
            },
            new[]
            {
                new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35),
            });

        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(31), scenario, sink);

        simulation.AdvanceBy(TimeSpan.FromMinutes(6));
        var result = simulation.ReassignStand("AT3012", "G1");

        Assert.False(result.Applied);
        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"StandAssignmentRejected\"") && line.Contains("\"level\":\"ERROR\"") && line.Contains("\"flight\":\"AT3012\""));
    }

    [Fact]
    public void StandReassignIsRecordedAndReplayedIdentically()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "AirportTycoon-Tkt010Replay", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);

        try
        {
            var dataRoot = Path.Combine(tempRoot, "data");
            var scenariosRoot = Path.Combine(dataRoot, "scenarios");
            Directory.CreateDirectory(scenariosRoot);

            var scenarioPath = Path.Combine(scenariosRoot, "stand-replay.json");
            File.WriteAllText(Path.Combine(dataRoot, "aircraft-types.json"), """
            {
              "types": [
                { "typeId": "B738", "sizeClass": "narrow", "seats": 189, "baseTurnaroundMinutes": 35 }
              ]
            }
            """);
            File.WriteAllText(scenarioPath, """
            {
              "scenarioId": "stand-replay",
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

            var options = new GameSimulationSessionOptions(
                scenarioPath,
                Path.Combine(tempRoot, "sim.jsonl"),
                Path.Combine(tempRoot, "replay.json"),
                "res://Main.tscn",
                "0.2.0-dev",
                20260705,
                SimulationSpeed.OneX);

            string simLogPath;
            string replayPath;

            using (var session = new GameSimulationSession(options))
            {
                session.AdvanceFrame(1.0d);
                var result = session.ApplyStandReassign("AT4002", "G2");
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
            Assert.Contains("\"CommandType\": \"ReassignStand\"", replayJson);
            Assert.Contains("\"StandId\": \"G2\"", replayJson);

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
}
