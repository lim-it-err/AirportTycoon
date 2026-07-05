using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt011TowerRuntimeTests
{
    [Fact]
    public void LayoutLoaderRejectsScenarioStandWithoutMapping()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "AirportTycoon-Tkt011Layout", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(tempRoot, "data", "airports"));

        try
        {
            var scenario = new AirportScenario(
                "layout-test",
                "RWY14R",
                TimeSpan.FromHours(6),
                TimeSpan.FromHours(8),
                new[]
                {
                    new FlightRotationPlan("ROT-1", "HL1", "AT1", "AT2", TimeSpan.FromHours(6), TimeSpan.FromHours(7), 35, aircraftTypeId: "B738"),
                },
                new[]
                {
                    new StandDefinition("G1", StandType.ContactSingle),
                },
                new[]
                {
                    new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35),
                });

            var layoutPath = Path.Combine(tempRoot, "data", "airports", "layout.json");
            File.WriteAllText(layoutPath, """
            {
              "airportId": "GMP",
              "viewport": { "width": 1920, "height": 1080 },
              "nodes": [
                { "nodeId": "RW14R-THR", "x": 180, "y": 380, "kind": "runwayEnd" },
                { "nodeId": "RW14R-EXIT", "x": 780, "y": 380, "kind": "runwayEnd" }
              ],
              "edges": [
                { "from": "RW14R-THR", "to": "RW14R-EXIT", "kind": "runway" }
              ],
              "runways": [
                { "runwayId": "RWY14R", "thresholdNode": "RW14R-THR", "exitNode": "RW14R-EXIT", "active": true }
              ],
              "standNodes": {
              }
            }
            """);

            var exception = Assert.Throws<InvalidOperationException>(() => AirportLayoutLoader.Load(layoutPath, scenario));
            Assert.Contains("standNodes", exception.Message);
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
    public void TowerTrackerBuildsHoldQueueAndAmberCongestionFromTaxiHoldEvents()
    {
        var scenario = ReplayScenarioLoader.Load(Path.Combine(FindRepositoryRoot(), "data", "scenarios", "gmp-day1.json"));
        var layout = AirportLayoutLoader.Load(Path.Combine(FindRepositoryRoot(), "data", "airports", "gmp-layout.json"), scenario);
        var tracker = new TowerTrafficTracker(layout, scenario);
        var rotations = scenario.Rotations.Take(3).ToArray();

        tracker.ApplyEvents(rotations.SelectMany(rotation => new[]
        {
            new SimEventRecord(
                TimeSpan.FromHours(6),
                1 + Array.IndexOf(rotations, rotation) * 2,
                "AircraftLanded",
                new[]
                {
                    SimEventField.FromString("flight", rotation.ArrivalFlightNumber),
                    SimEventField.FromString("runway", scenario.RunwayId),
                    SimEventField.FromString("slot", rotation.ArrivalSlotTime.ToString(@"hh\:mm")),
                    SimEventField.FromNumber("delayMin", 0),
                }),
            new SimEventRecord(
                TimeSpan.FromHours(6),
                2 + Array.IndexOf(rotations, rotation) * 2,
                "TaxiHold",
                new[]
                {
                    SimEventField.FromString("flight", rotation.ArrivalFlightNumber),
                    SimEventField.FromString("aircraft", rotation.AircraftId),
                    SimEventField.FromString("reason", "NoGateAvailable"),
                }),
        }));

        var state = tracker.BuildViewState();

        Assert.Equal(3, state.Aircraft.Count(aircraft => aircraft.IsHolding));
        Assert.Contains(state.Congestions, congestion => congestion.Severity == TowerCongestionSeverity.Amber && congestion.AircraftCount == 3);
        Assert.Equal(3, state.Aircraft.Where(aircraft => aircraft.IsHolding).Select(aircraft => aircraft.Position).Distinct().Count());
    }

    [Fact]
    public void TowerTrackerMapsStandPenaltyAndOccupancyFromStandEvents()
    {
        var scenario = ReplayScenarioLoader.Load(Path.Combine(FindRepositoryRoot(), "data", "scenarios", "gmp-day1.json"));
        var layout = AirportLayoutLoader.Load(Path.Combine(FindRepositoryRoot(), "data", "airports", "gmp-layout.json"), scenario);
        var tracker = new TowerTrafficTracker(layout, scenario);
        var rotation = scenario.Rotations.Single(item => item.RotationId == "ROT-GMP-014");

        tracker.ApplyEvents(new[]
        {
            new SimEventRecord(
                TimeSpan.FromHours(12.5),
                1,
                "AircraftLanded",
                new[]
                {
                    SimEventField.FromString("flight", rotation.ArrivalFlightNumber),
                    SimEventField.FromString("runway", scenario.RunwayId),
                    SimEventField.FromString("slot", rotation.ArrivalSlotTime.ToString(@"hh\:mm")),
                    SimEventField.FromNumber("delayMin", 0),
                }),
            new SimEventRecord(
                TimeSpan.FromHours(12.5),
                2,
                "StandAssigned",
                new[]
                {
                    SimEventField.FromString("arrivalFlight", rotation.ArrivalFlightNumber),
                    SimEventField.FromString("departureFlight", rotation.DepartureFlightNumber),
                    SimEventField.FromString("stand", "G1"),
                    SimEventField.FromString("standType", "contact-single"),
                    SimEventField.FromNumber("penaltyMin", 15),
                }),
            new SimEventRecord(
                TimeSpan.FromHours(12.5),
                3,
                "TurnAroundStarted",
                new[]
                {
                    SimEventField.FromString("arrivalFlight", rotation.ArrivalFlightNumber),
                    SimEventField.FromString("departureFlight", rotation.DepartureFlightNumber),
                    SimEventField.FromString("stand", "G1"),
                    SimEventField.FromNumber("penaltyMin", 15),
                }),
        });

        tracker.Advance(20.0d, SimulationSpeed.OneX);
        var state = tracker.BuildViewState();

        Assert.Contains(state.Stands, stand => stand.StandId == "G1" && stand.OccupiedFlightNumber == rotation.DepartureFlightNumber && stand.PenaltyMinutes == 15);
        Assert.Contains(state.Aircraft, aircraft => aircraft.DepartureFlightNumber == rotation.DepartureFlightNumber && aircraft.PenaltyMinutes == 15);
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
