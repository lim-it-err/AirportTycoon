using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt049GroundHoldUxTests
{
    [Fact]
    public void GateHoldReminderRealertsEveryThirtyMinutesAndWaitingSnapshotKeepsElapsedTime()
    {
        var scenario = CreateGateHoldScenario();
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(4901), scenario, sink);

        simulation.AdvanceBy(TimeSpan.FromMinutes(96));
        var snapshot = simulation.GetBoardSnapshot();

        Assert.Contains(snapshot.WaitingFlights, flight =>
            flight.ArrivalFlightNumber == "AT4911" &&
            flight.WaitingReason == "게이트 대기" &&
            flight.OnboardWaitMinutes >= 60);
        Assert.Contains(sink.Records, record =>
            record.Type == "GateHoldReminder" &&
            GetField(record, "flight") == "AT4911" &&
            GetInt(record, "waitMinutes") == 30);
        Assert.Contains(sink.Records, record =>
            record.Type == "GateHoldReminder" &&
            GetField(record, "flight") == "AT4911" &&
            GetInt(record, "waitMinutes") == 60);
        Assert.Equal(2, sink.Records.Count(record => record.Type == "GateHoldReminder" && GetField(record, "flight") == "AT4911"));
    }

    [Fact]
    public void TowerTrackerKeepsGateHoldAircraftAtHoldPoint()
    {
        var scenario = ReplayScenarioLoader.Load(Path.Combine(FindRepositoryRoot(), "data", "scenarios", "gmp-day1.json"));
        var layout = AirportLayoutLoader.Load(Path.Combine(FindRepositoryRoot(), "data", "airports", "gmp-layout.json"), scenario);
        var tracker = new TowerTrafficTracker(layout, scenario);
        var rotation = scenario.Rotations[0];

        tracker.ApplyEvents(new[]
        {
            new SimEventRecord(
                TimeSpan.FromHours(6),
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
                TimeSpan.FromHours(6),
                2,
                "TaxiHold",
                new[]
                {
                    SimEventField.FromString("flight", rotation.ArrivalFlightNumber),
                    SimEventField.FromString("aircraft", rotation.AircraftId),
                    SimEventField.FromString("reason", "NoGateAvailable"),
                }),
        });
        var initial = tracker.BuildViewState().Aircraft.Single(aircraft => aircraft.ArrivalFlightNumber == rotation.ArrivalFlightNumber);

        tracker.Advance(240.0d, SimulationSpeed.SixteenX);
        var later = tracker.BuildViewState().Aircraft.Single(aircraft => aircraft.ArrivalFlightNumber == rotation.ArrivalFlightNumber);

        Assert.True(initial.IsHolding);
        Assert.True(later.IsHolding);
        Assert.Equal(initial.Position, later.Position);
        Assert.Equal("NoGateAvailable", later.WaitingReason);
    }

    private static AirportScenario CreateGateHoldScenario()
    {
        return new AirportScenario(
            "tkt-049-gate-hold",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(9),
            new[]
            {
                new FlightRotationPlan("ROT-4901", "HL4901", "AT4901", "AT4902", TimeSpan.FromHours(6), TimeSpan.FromHours(8), 120, aircraftTypeId: "B738"),
                new FlightRotationPlan("ROT-4902", "HL4902", "AT4911", "AT4912", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(30), TimeSpan.FromHours(8) + TimeSpan.FromMinutes(30), 35, aircraftTypeId: "B738"),
            },
            new[]
            {
                new StandDefinition("G1", StandType.ContactSingle),
            },
            new[]
            {
                new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35),
            });
    }

    private static string? GetField(SimEventRecord record, string name)
    {
        return record.Fields.FirstOrDefault(field => string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase))?.ToDisplayString();
    }

    private static int GetInt(SimEventRecord record, string name)
    {
        var value = GetField(record, name);
        return int.TryParse(value, out var parsed) ? parsed : 0;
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
