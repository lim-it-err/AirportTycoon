using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt065MultiRunwayTests
{
    private static readonly string[] LegacySingleRunwayScenarioIds =
    {
        "m0-basic",
        "gmp-day1",
        "gmp-day2",
        "cju-day1",
        "gmp-fog",
        "cju-typhoon",
        "gmp-blizzard",
        "gmp-chuseok",
        "gmp-aog",
        "gmp-summit",
        "gmp-bus-strike",
        "gmp-suneung",
        "gmp-redeye-inbound",
        "cju-fieldtrip",
        "gmp-calm-bonus",
    };

    [Fact]
    public void LegacySingleRunwayScenariosKeepShapeAndReplayDeterminism()
    {
        foreach (var scenarioId in LegacySingleRunwayScenarioIds)
        {
            var scenario = ReplayScenarioLoader.Load(Path.Combine(FindRepositoryRoot(), "data", "scenarios", $"{scenarioId}.json"));
            var first = RunScenario(scenario);
            var second = RunScenario(scenario);

            Assert.Equal(new[] { scenario.RunwayId }, scenario.Runways);
            Assert.Equal(first.JsonLines, second.JsonLines);
            Assert.Contains(first.Records, record => record.Type == "SimulationFinished");
        }
    }

    [Fact]
    public void ScenarioLoaderParsesRunwaysAndRunwayScopedDefinitions()
    {
        var path = WriteScenarioJson("""
            {
              "scenarioId": "tkt-065-loader",
              "runwayId": "RWY14R",
              "runways": ["RWY14R", "RWY14L"],
              "startTime": "06:00",
              "endTime": "07:30",
              "rotations": [
                {
                  "rotationId": "ROT-651",
                  "aircraftId": "HL0651",
                  "arrivalFlightNumber": "KE0651",
                  "departureFlightNumber": "KE0652",
                  "arrivalSlotTime": "06:10",
                  "departureSlotTime": "06:45",
                  "minimumTurnaroundMinutes": 35,
                  "runwayId": "RWY14L"
                }
              ],
              "runwayCapacityProfiles": [
                { "startTime": "06:20", "endTime": "06:40", "capacityPerHour": 8, "forecastLeadMinutes": 10, "reason": "Fog", "runwayId": "RWY14L" }
              ],
              "runwayClosures": [
                { "startTime": "06:25", "endTime": "06:35", "reason": "Inspection", "diversionAfterMinutes": 45, "runwayId": "RWY14L" }
              ]
            }
            """);

        var scenario = ReplayScenarioLoader.Load(path);

        Assert.Equal(new[] { "RWY14R", "RWY14L" }, scenario.Runways);
        Assert.Equal("RWY14L", scenario.Rotations[0].RunwayId);
        Assert.Equal("RWY14L", scenario.Rotations[0].ArrivalRunwayId);
        Assert.Equal("RWY14L", scenario.Rotations[0].DepartureRunwayId);
        Assert.Equal("RWY14L", scenario.RunwayCapacityProfiles[0].RunwayId);
        Assert.Equal("RWY14L", scenario.RunwayClosures[0].RunwayId);
    }

    [Fact]
    public void IndependentRunwaySlotTablesAllowSameTimeOnDifferentRunways()
    {
        var scenario = CreateTwoRunwayScenario(Array.Empty<RunwayClosureWindow>());
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(6501), scenario, sink);

        simulation.Run(SimulationSpeed.OneX);
        var snapshot = simulation.GetBoardSnapshot();

        Assert.Contains(sink.Records, record => record.Type == "SlotAssigned" && GetField(record, "flight") == "KE6501" && GetField(record, "runway") == "RWY14R" && GetField(record, "slot") == "06:10");
        Assert.Contains(sink.Records, record => record.Type == "SlotAssigned" && GetField(record, "flight") == "KE6511" && GetField(record, "runway") == "RWY14L" && GetField(record, "slot") == "06:10");
        Assert.Equal(new[] { "RWY14R", "RWY14L" }, snapshot.RunwayIds);
        Assert.Contains(snapshot.Flights, flight => flight.FlightNumber == "KE6501" && flight.RunwayId == "RWY14R");
        Assert.Contains(snapshot.Flights, flight => flight.FlightNumber == "KE6511" && flight.RunwayId == "RWY14L");
    }

    [Fact]
    public void RunwayClosureOnlyDelaysFlightsAssignedToThatRunway()
    {
        var closure = new RunwayClosureWindow(
            TimeSpan.FromHours(6) + TimeSpan.FromMinutes(5),
            TimeSpan.FromHours(6) + TimeSpan.FromMinutes(25),
            "Inspection",
            diversionAfterMinutes: 45,
            runwayId: "RWY14R");
        var scenario = CreateTwoRunwayScenario(new[] { closure });
        var first = RunScenario(scenario);
        var second = RunScenario(scenario);

        Assert.Equal(first.JsonLines, second.JsonLines);
        Assert.Contains(first.Records, record => record.Type == "RunwayClosed" && GetField(record, "runway") == "RWY14R");
        Assert.Contains(first.Records, record => record.Type == "AirborneHolding" && GetField(record, "flight") == "KE6501" && GetInt(record, "delayMin") == 20);
        Assert.Contains(first.Records, record => record.Type == "AircraftLanded" && GetField(record, "flight") == "KE6501" && GetInt(record, "delayMin") == 20);
        Assert.Contains(first.Records, record => record.Type == "AircraftLanded" && GetField(record, "flight") == "KE6511" && GetField(record, "runway") == "RWY14L" && GetInt(record, "delayMin") == 0);
        Assert.DoesNotContain(first.Records, record => record.Type == "AirborneHolding" && GetField(record, "flight") == "KE6511");
    }

    private static AirportScenario CreateTwoRunwayScenario(IEnumerable<RunwayClosureWindow> closures)
    {
        return new AirportScenario(
            "tkt-065-two-runway",
            "RWY14R",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(7) + TimeSpan.FromMinutes(30),
            new[]
            {
                new FlightRotationPlan("ROT-6501", "HL6501", "KE6501", "KE6502", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(10), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(50), 35, runwayId: "RWY14R"),
                new FlightRotationPlan("ROT-6511", "HL6511", "KE6511", "KE6512", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(10), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(50), 35, runwayId: "RWY14L"),
            },
            runwayClosures: closures,
            runways: new[] { "RWY14R", "RWY14L" });
    }

    private static InMemorySimEventSink RunScenario(AirportScenario scenario)
    {
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(6502), scenario, sink);
        simulation.Run(SimulationSpeed.OneX);
        return sink;
    }

    private static string WriteScenarioJson(string json)
    {
        var path = Path.Combine(Path.GetTempPath(), "airporttycoon-tkt065-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, json);
        return path;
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
