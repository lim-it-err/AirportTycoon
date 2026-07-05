using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt012BoardSessionTests
{
    [Fact]
    public void BoardSnapshotExposesStandOccupancyAndGateWaitingTray()
    {
        var tempRoot = CreateScenarioRoot();

        try
        {
            WriteAircraftTypes(tempRoot);
            var scenarioPath = Path.Combine(tempRoot, "data", "scenarios", "board-stands.json");
            File.WriteAllText(scenarioPath, """
            {
              "scenarioId": "board-stands",
              "runwayId": "RWY14R",
              "startTime": "06:00",
              "endTime": "08:00",
              "stands": [
                { "standId": "G1", "type": "contact-single" }
              ],
              "rotations": [
                { "rotationId": "ROT-1", "aircraftId": "HL1001", "aircraftType": "B738", "arrivalFlightNumber": "AT1001", "departureFlightNumber": "AT1002", "arrivalSlotTime": "06:00", "departureSlotTime": "07:00", "minimumTurnaroundMinutes": 35 },
                { "rotationId": "ROT-2", "aircraftId": "HL1002", "aircraftType": "B738", "arrivalFlightNumber": "AT1011", "departureFlightNumber": "AT1012", "arrivalSlotTime": "06:05", "departureSlotTime": "07:30", "minimumTurnaroundMinutes": 35 }
              ]
            }
            """);

            using var session = new GameSimulationSession(new GameSimulationSessionOptions(
                scenarioPath,
                Path.Combine(tempRoot, "sim.jsonl"),
                Path.Combine(tempRoot, "replay.json"),
                "res://Main.tscn",
                "0.3.0-dev",
                20260705,
                SimulationSpeed.OneX));

            for (var i = 0; i < 6; i++)
            {
                session.AdvanceFrame(1.0d);
            }

            var snapshot = session.GetBoardSnapshot();

            Assert.Contains(snapshot.Stands, stand => stand.StandId == "G1" && stand.DepartureFlightNumber == "AT1002");
            Assert.Contains(snapshot.WaitingFlights, flight => flight.ArrivalFlightNumber == "AT1011" && flight.WaitingReason == "게이트 대기");
        }
        finally
        {
            Cleanup(tempRoot);
        }
    }

    [Fact]
    public void StandPreviewMapReflectsOccupiedAndPenaltyStands()
    {
        var tempRoot = CreateScenarioRoot();

        try
        {
            WriteAircraftTypes(tempRoot);
            var scenarioPath = Path.Combine(tempRoot, "data", "scenarios", "stand-preview.json");
            File.WriteAllText(scenarioPath, """
            {
              "scenarioId": "stand-preview",
              "runwayId": "RWY14R",
              "startTime": "06:00",
              "endTime": "08:00",
              "stands": [
                { "standId": "G1", "type": "contact-single" },
                { "standId": "G3", "type": "contact-double" }
              ],
              "rotations": [
                { "rotationId": "ROT-1", "aircraftId": "HL2001", "aircraftType": "B738", "arrivalFlightNumber": "AT2001", "departureFlightNumber": "AT2002", "arrivalSlotTime": "06:00", "departureSlotTime": "07:00", "minimumTurnaroundMinutes": 35 },
                { "rotationId": "ROT-2", "aircraftId": "HL2002", "aircraftType": "B772", "arrivalFlightNumber": "AT2011", "departureFlightNumber": "AT2012", "arrivalSlotTime": "06:10", "departureSlotTime": "07:20", "minimumTurnaroundMinutes": 60 }
              ]
            }
            """);

            using var session = new GameSimulationSession(new GameSimulationSessionOptions(
                scenarioPath,
                Path.Combine(tempRoot, "sim.jsonl"),
                Path.Combine(tempRoot, "replay.json"),
                "res://Main.tscn",
                "0.3.0-dev",
                20260705,
                SimulationSpeed.OneX));

            for (var i = 0; i < 11; i++)
            {
                session.AdvanceFrame(1.0d);
            }

            var previews = session.BuildStandPreviewMap("AT2012");

            Assert.Contains(previews, preview => preview.StandId == "G1" && !preview.CanApply && preview.RejectionReason is not null);
            Assert.Contains(previews, preview => preview.StandId == "G3" && preview.CanApply && preview.PenaltyMinutes == 0);
        }
        finally
        {
            Cleanup(tempRoot);
        }
    }

    private static string CreateScenarioRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "AirportTycoon-Tkt012", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "data", "scenarios"));
        return root;
    }

    private static void WriteAircraftTypes(string root)
    {
        File.WriteAllText(Path.Combine(root, "data", "aircraft-types.json"), """
        {
          "types": [
            { "typeId": "B738", "sizeClass": "narrow", "seats": 189, "baseTurnaroundMinutes": 35 },
            { "typeId": "B772", "sizeClass": "wide", "seats": 340, "baseTurnaroundMinutes": 60 }
          ]
        }
        """);
    }

    private static void Cleanup(string root)
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
