using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class ScenarioValidationTests
{
    [Fact]
    public void GmpDay1FastForwardCompletesWithExpectedEventRange()
    {
        var scenarioPath = Path.Combine(FindRepositoryRoot(), "data", "scenarios", "gmp-day1.json");
        var scenario = ReplayScenarioLoader.Load(scenarioPath);
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(
            new ManualSimClock(scenario.StartTime),
            new SeededRng(20260705),
            scenario,
            sink);

        simulation.Run(SimulationSpeed.SixteenX);

        Assert.Equal(29, scenario.Rotations.Count);
        Assert.InRange(sink.Records.Count, 530, 560);
        Assert.Contains(sink.Records, record => record.Type == "SimulationFinished");
        Assert.Contains(sink.Records, record => record.Type == "DelayInjected");
        Assert.Contains(sink.Records, record => record.Type == "TurnAroundWarning");
        Assert.Contains(sink.Records, record => record.Type == "StandAssigned");
        Assert.Contains(sink.Records, record => record.Type == "StandReleased");
        Assert.Contains(sink.Records, record => record.Type == "PassengerPhaseChanged");
        Assert.Contains(sink.Records, record => record.Type == "SatisfactionChanged");
        Assert.Contains(sink.Records, record => record.Type == "InboundStatusChanged");
    }

    [Fact]
    public void GmpDay1WithSameSeedProducesIdenticalEventStream()
    {
        var scenarioPath = Path.Combine(FindRepositoryRoot(), "data", "scenarios", "gmp-day1.json");
        var scenario = ReplayScenarioLoader.Load(scenarioPath);

        var firstRun = RunScenario(scenario, 20260705);
        var secondRun = RunScenario(scenario, 20260705);

        Assert.Equal(firstRun, secondRun);
    }

    [Fact]
    public void UnknownRunwayIsRejectedWithClearMessage()
    {
        var path = WriteTempScenario("""
        {
          "scenarioId": "invalid-runway",
          "runwayId": "RWY99",
          "startTime": "06:00",
          "endTime": "08:00",
          "rotations": []
        }
        """);

        var exception = Assert.Throws<InvalidOperationException>(() => ReplayScenarioLoader.Load(path));
        Assert.Contains("존재하지 않는 활주로 참조", exception.Message);
    }

    [Fact]
    public void TimeReversalIsRejectedWithClearMessage()
    {
        var path = WriteTempScenario("""
        {
          "scenarioId": "invalid-time",
          "runwayId": "RWY14R",
          "startTime": "06:00",
          "endTime": "08:00",
          "rotations": [
            {
              "rotationId": "ROT-001",
              "aircraftId": "HL0001",
              "arrivalFlightNumber": "AT0001",
              "departureFlightNumber": "AT0002",
              "arrivalSlotTime": "07:00",
              "departureSlotTime": "06:30",
              "minimumTurnaroundMinutes": 35
            }
          ]
        }
        """);

        var exception = Assert.Throws<InvalidOperationException>(() => ReplayScenarioLoader.Load(path));
        Assert.Contains("시간 역전", exception.Message);
    }

    [Fact]
    public void MissingAircraftReferenceIsRejectedWithClearMessage()
    {
        var path = WriteTempScenario("""
        {
          "scenarioId": "invalid-aircraft",
          "runwayId": "RWY14R",
          "startTime": "06:00",
          "endTime": "08:00",
          "rotations": [
            {
              "rotationId": "ROT-001",
              "aircraftId": "",
              "arrivalFlightNumber": "AT0001",
              "departureFlightNumber": "AT0002",
              "arrivalSlotTime": "06:30",
              "departureSlotTime": "07:10",
              "minimumTurnaroundMinutes": 35
            }
          ]
        }
        """);

        var exception = Assert.Throws<InvalidOperationException>(() => ReplayScenarioLoader.Load(path));
        Assert.Contains("기체 참조", exception.Message);
    }

    [Fact]
    public void UnknownAircraftTypeIsRejectedWithClearMessage()
    {
        var tempRoot = CreateTempScenarioRoot();
        File.WriteAllText(Path.Combine(tempRoot, "data", "aircraft-types.json"), """
        {
          "types": [
            { "typeId": "B738", "sizeClass": "narrow", "seats": 189, "baseTurnaroundMinutes": 35 }
          ]
        }
        """);

        var path = Path.Combine(tempRoot, "data", "scenarios", "scenario.json");
        File.WriteAllText(path, """
        {
          "scenarioId": "invalid-aircraft-type",
          "runwayId": "RWY14R",
          "startTime": "06:00",
          "endTime": "08:00",
          "stands": [
            { "standId": "G1", "type": "contact-single" }
          ],
          "rotations": [
            {
              "rotationId": "ROT-001",
              "aircraftId": "HL0001",
              "aircraftType": "B772",
              "arrivalFlightNumber": "AT0001",
              "departureFlightNumber": "AT0002",
              "arrivalSlotTime": "06:30",
              "departureSlotTime": "07:10",
              "minimumTurnaroundMinutes": 35
            }
          ]
        }
        """);

        var exception = Assert.Throws<InvalidOperationException>(() => ReplayScenarioLoader.Load(path));
        Assert.Contains("존재하지 않는 aircraftType 참조", exception.Message);
    }

    [Fact]
    public void DuplicateStandIdIsRejectedWithClearMessage()
    {
        var tempRoot = CreateTempScenarioRoot();
        File.WriteAllText(Path.Combine(tempRoot, "data", "aircraft-types.json"), """
        {
          "types": [
            { "typeId": "B738", "sizeClass": "narrow", "seats": 189, "baseTurnaroundMinutes": 35 }
          ]
        }
        """);

        var path = Path.Combine(tempRoot, "data", "scenarios", "scenario.json");
        File.WriteAllText(path, """
        {
          "scenarioId": "duplicate-stand",
          "runwayId": "RWY14R",
          "startTime": "06:00",
          "endTime": "08:00",
          "stands": [
            { "standId": "G1", "type": "contact-single" },
            { "standId": "G1", "type": "remote" }
          ],
          "rotations": [
            {
              "rotationId": "ROT-001",
              "aircraftId": "HL0001",
              "aircraftType": "B738",
              "arrivalFlightNumber": "AT0001",
              "departureFlightNumber": "AT0002",
              "arrivalSlotTime": "06:30",
              "departureSlotTime": "07:10",
              "minimumTurnaroundMinutes": 35
            }
          ]
        }
        """);

        var exception = Assert.Throws<InvalidOperationException>(() => ReplayScenarioLoader.Load(path));
        Assert.Contains("중복 standId", exception.Message);
    }

    [Fact]
    public void InvalidLoadFactorIsRejectedWithClearMessage()
    {
        var path = WriteTempScenario("""
        {
          "scenarioId": "invalid-load-factor",
          "runwayId": "RWY14R",
          "startTime": "06:00",
          "endTime": "08:00",
          "rotations": [
            {
              "rotationId": "ROT-001",
              "aircraftId": "HL0001",
              "arrivalFlightNumber": "AT0001",
              "departureFlightNumber": "AT0002",
              "arrivalSlotTime": "06:30",
              "departureSlotTime": "07:10",
              "minimumTurnaroundMinutes": 35,
              "loadFactor": 1.2
            }
          ]
        }
        """);

        var exception = Assert.Throws<InvalidOperationException>(() => ReplayScenarioLoader.Load(path));
        Assert.Contains("loadFactor 범위를 벗어났습니다", exception.Message);
    }

    [Fact]
    public void InvalidBusFleetCountIsRejectedWithClearMessage()
    {
        var path = WriteTempScenario("""
        {
          "scenarioId": "invalid-bus-fleet",
          "runwayId": "RWY14R",
          "startTime": "06:00",
          "endTime": "08:00",
          "busFleet": { "count": 0, "roundTripMinutes": 8 },
          "rotations": []
        }
        """);

        var exception = Assert.Throws<InvalidOperationException>(() => ReplayScenarioLoader.Load(path));
        Assert.Contains("busFleet.count 는 1 이상", exception.Message);
    }

    private static string WriteTempScenario(string json)
    {
        var directory = Path.Combine(Path.GetTempPath(), "AirportTycoon-ScenarioValidation", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "scenario.json");
        File.WriteAllText(path, json);
        return path;
    }

    private static string CreateTempScenarioRoot()
    {
        var directory = Path.Combine(Path.GetTempPath(), "AirportTycoon-ScenarioValidation", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(directory, "data", "scenarios"));
        return directory;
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

    private static IReadOnlyList<string> RunScenario(AirportScenario scenario, int seed)
    {
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(
            new ManualSimClock(scenario.StartTime),
            new SeededRng(seed),
            scenario,
            sink);

        simulation.Run(SimulationSpeed.SixteenX);
        return sink.JsonLines;
    }
}
