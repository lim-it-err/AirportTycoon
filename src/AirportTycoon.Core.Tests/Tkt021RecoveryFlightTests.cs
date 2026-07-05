using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt021RecoveryFlightTests
{
    [Fact]
    public void ScenarioLoaderParsesRecoveryProfileAndAppliesLccDefault()
    {
        var path = WriteTempScenario("""
        {
          "scenarioId": "recovery-profile-default",
          "runwayId": "RWY14R",
          "startTime": "06:00",
          "endTime": "09:00",
          "rotations": [
            { "rotationId": "ROT-LCC", "aircraftId": "HL2101", "arrivalFlightNumber": "7C2101", "departureFlightNumber": "7C2102", "arrivalSlotTime": "06:00", "departureSlotTime": "06:45", "minimumTurnaroundMinutes": 35 },
            { "rotationId": "ROT-FSC", "aircraftId": "HL2102", "arrivalFlightNumber": "KE2101", "departureFlightNumber": "KE2102", "arrivalSlotTime": "07:00", "departureSlotTime": "07:45", "minimumTurnaroundMinutes": 35, "recoveryProfile": "none" }
          ]
        }
        """);

        var scenario = ReplayScenarioLoader.Load(path);

        Assert.Equal(RecoveryProfile.Aggressive, scenario.Rotations[0].RecoveryProfile);
        Assert.Equal(RecoveryProfile.None, scenario.Rotations[1].RecoveryProfile);
    }

    [Fact]
    public void AggressiveRecoveryReducesNextArrivalDelayAfterLargeDepartureDelay()
    {
        var sink = new InMemorySimEventSink();
        var scenario = CreateScenario(RecoveryProfile.Aggressive, firstTurnaroundMinutes: 50);
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(2101), scenario, sink);

        simulation.AdvanceBy(TimeSpan.FromHours(1));
        var nextArrival = simulation.GetBoardSnapshot().Flights.Single(flight => flight.FlightNumber == "7C2103");
        var recoveryEvent = sink.Records.Single(record => record.Type == "RecoveryFlightTime");

        Assert.InRange(GetInt(recoveryEvent, "savedMin"), 5, 9);
        Assert.Equal(20 - GetInt(recoveryEvent, "savedMin"), nextArrival.DelayMinutes);
        Assert.Contains(sink.Records, record =>
            record.Type == "RecoveryFlightTime" &&
            GetField(record, "flight") == "7C2103" &&
            GetField(record, "profile") == "aggressive");
    }

    [Fact]
    public void RecoveryDoesNotApplyForNoneProfileOrSmallDepartureDelay()
    {
        var noneSink = new InMemorySimEventSink();
        var noneScenario = CreateScenario(RecoveryProfile.None, firstTurnaroundMinutes: 50);
        var noneSimulation = new M0Simulation(new ManualSimClock(noneScenario.StartTime), new SeededRng(2102), noneScenario, noneSink);

        noneSimulation.AdvanceBy(TimeSpan.FromHours(1));

        Assert.DoesNotContain(noneSink.Records, record => record.Type == "RecoveryFlightTime");
        Assert.Equal(20, noneSimulation.GetBoardSnapshot().Flights.Single(flight => flight.FlightNumber == "7C2103").DelayMinutes);

        var smallDelaySink = new InMemorySimEventSink();
        var smallDelayScenario = CreateScenario(RecoveryProfile.Aggressive, firstTurnaroundMinutes: 44);
        var smallDelaySimulation = new M0Simulation(new ManualSimClock(smallDelayScenario.StartTime), new SeededRng(2103), smallDelayScenario, smallDelaySink);

        smallDelaySimulation.AdvanceBy(TimeSpan.FromHours(1));

        Assert.DoesNotContain(smallDelaySink.Records, record => record.Type == "RecoveryFlightTime");
        Assert.Equal(20, smallDelaySimulation.GetBoardSnapshot().Flights.Single(flight => flight.FlightNumber == "7C2103").DelayMinutes);
    }

    [Fact]
    public void RecoveryFlightTimeRemainsDeterministic()
    {
        var scenario = CreateScenario(RecoveryProfile.Aggressive, firstTurnaroundMinutes: 50);

        var first = RunScenario(scenario);
        var second = RunScenario(scenario);

        Assert.Equal(first, second);
        Assert.Contains(first, line => line.Contains("\"type\":\"RecoveryFlightTime\""));
    }

    private static AirportScenario CreateScenario(RecoveryProfile recoveryProfile, int firstTurnaroundMinutes)
    {
        return new AirportScenario(
            "recovery-flight",
            "RWY14R",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(10),
            new[]
            {
                new FlightRotationPlan(
                    "ROT-2101",
                    "HL2101",
                    "7C2101",
                    "7C2102",
                    TimeSpan.FromHours(6),
                    TimeSpan.FromHours(6) + TimeSpan.FromMinutes(30),
                    firstTurnaroundMinutes,
                    aircraftTypeId: "B738",
                    recoveryProfile: RecoveryProfile.Aggressive),
                new FlightRotationPlan(
                    "ROT-2102",
                    "HL2101",
                    "7C2103",
                    "7C2104",
                    TimeSpan.FromHours(8),
                    TimeSpan.FromHours(8) + TimeSpan.FromMinutes(45),
                    35,
                    plannedArrivalDelayMinutes: 20,
                    aircraftTypeId: "B738",
                    recoveryProfile: recoveryProfile),
            },
            aircraftTypes: new[]
            {
                new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35),
            });
    }

    private static IReadOnlyList<string> RunScenario(AirportScenario scenario)
    {
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(
            new ManualSimClock(scenario.StartTime),
            new SeededRng(2104),
            scenario,
            sink);

        simulation.Run(SimulationSpeed.SixteenX);
        return sink.JsonLines;
    }

    private static string WriteTempScenario(string json)
    {
        var directory = Path.Combine(Path.GetTempPath(), "AirportTycoon-Tkt021", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "scenario.json");
        File.WriteAllText(path, json);
        return path;
    }

    private static string? GetField(SimEventRecord record, string name)
    {
        return record.Fields.FirstOrDefault(field => string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase))?.ToDisplayString();
    }

    private static int GetInt(SimEventRecord record, string name)
    {
        var value = GetField(record, name);
        return value is null ? 0 : int.Parse(value);
    }
}
