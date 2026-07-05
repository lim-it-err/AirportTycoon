using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt019VisualizationRuntimeTests
{
    [Fact]
    public void BoardSnapshotExposesBusFleetPassengerAndBusQueueState()
    {
        var scenario = new AirportScenario(
            "viz-m3",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(9),
            new[]
            {
                new FlightRotationPlan("ROT-1901", "HL1901", "AT1901", "AT1902", TimeSpan.FromHours(6), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(50), 35, aircraftTypeId: "B738"),
            },
            new[]
            {
                new StandDefinition("R1", StandType.Remote),
            },
            new[]
            {
                new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35),
            },
            new BusFleetDefinition(1, 8));

        var simulation = new M0Simulation(
            new ManualSimClock(scenario.StartTime),
            new SeededRng(20260705),
            scenario,
            new InMemorySimEventSink());

        BoardSnapshot? snapshot = null;
        for (var index = 0; index < 90; index++)
        {
            snapshot = simulation.GetBoardSnapshot();
            if (snapshot.BusFleet?.ActiveBuses > 0 &&
                snapshot.Stands.Any(stand => stand.WaitingPassengerCount > 0) &&
                snapshot.Flights.Any(flight => string.Equals(flight.WaitingReason, "BusQueue", StringComparison.OrdinalIgnoreCase)))
            {
                break;
            }

            simulation.AdvanceOneTick(SimulationSpeed.OneX);
        }

        Assert.NotNull(snapshot);
        Assert.NotNull(snapshot!.BusFleet);
        Assert.True(snapshot.BusFleet!.ActiveBuses > 0);
        Assert.True(snapshot.BusFleet.QueuedTrips >= 0);

        var stand = Assert.Single(snapshot.Stands);
        Assert.True(stand.WaitingPassengerCount > 0);
        Assert.True(stand.PassengerPhase is PassengerPhase.Turnaround or PassengerPhase.Boarding);

        var departure = snapshot.Flights.Single(flight => flight.FlightNumber == "AT1902");
        Assert.Equal("BusQueue", departure.WaitingReason);
        Assert.True(departure.PassengerCount > 0);
        Assert.True(departure.SatisfactionScore < 100);
    }

    [Fact]
    public void TowerTrackerRendersBusRoadTripsFromBusDispatchEvents()
    {
        var scenario = ReplayScenarioLoader.Load(Path.Combine(FindRepositoryRoot(), "data", "scenarios", "gmp-day1.json"));
        var layout = AirportLayoutLoader.Load(Path.Combine(FindRepositoryRoot(), "data", "airports", "gmp-layout.json"), scenario);
        var tracker = new TowerTrafficTracker(layout, scenario);

        tracker.ApplyEvents(new[]
        {
            new SimEventRecord(
                TimeSpan.FromHours(7),
                1,
                "BusDispatched",
                new[]
                {
                    SimEventField.FromString("flight", "KE1901"),
                    SimEventField.FromString("rotationId", "ROT-BUS-1"),
                    SimEventField.FromString("stand", "R1"),
                    SimEventField.FromString("phase", "boarding"),
                    SimEventField.FromNumber("tripIndex", 1),
                }),
        });

        tracker.Advance(4.0d, SimulationSpeed.OneX);
        var state = tracker.BuildViewState();

        var bus = Assert.Single(state.Buses);
        Assert.Equal("R1", bus.StandId);
        Assert.Equal("boarding", bus.Phase);
        Assert.True(bus.Progress > 0.0f);
    }

    [Fact]
    public void TowerTrackerKeepsBusQueueWaitAtRemoteStandInsteadOfHoldLine()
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
                    SimEventField.FromString("stand", "R1"),
                    SimEventField.FromString("standType", "remote"),
                    SimEventField.FromNumber("penaltyMin", 0),
                }),
            new SimEventRecord(
                TimeSpan.FromHours(12.5),
                3,
                "TurnAroundStarted",
                new[]
                {
                    SimEventField.FromString("arrivalFlight", rotation.ArrivalFlightNumber),
                    SimEventField.FromString("departureFlight", rotation.DepartureFlightNumber),
                    SimEventField.FromString("stand", "R1"),
                    SimEventField.FromNumber("penaltyMin", 0),
                }),
        });

        tracker.Advance(20.0d, SimulationSpeed.OneX);
        tracker.ApplyEvents(new[]
        {
            new SimEventRecord(
                TimeSpan.FromHours(12.5) + TimeSpan.FromMinutes(1),
                4,
                "TaxiHold",
                new[]
                {
                    SimEventField.FromString("flight", rotation.ArrivalFlightNumber),
                    SimEventField.FromString("aircraft", rotation.AircraftId),
                    SimEventField.FromString("reason", "BusQueue"),
                }),
        });

        var state = tracker.BuildViewState();
        var aircraft = Assert.Single(state.Aircraft.Where(item => item.ArrivalFlightNumber == rotation.ArrivalFlightNumber));

        Assert.Empty(state.Congestions);
        Assert.True(System.Numerics.Vector2.Distance(aircraft.Position, layout.GetStandNode("R1").Position) < 80.0f);
        Assert.Equal("BusQueue", aircraft.WaitingReason);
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
