using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Simulation;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt018SimulationTests
{
    [Fact]
    public void RemoteFlightsCreateBusQueueAndResolveAsTripsReturn()
    {
        var scenario = new AirportScenario(
            "bus-bottleneck",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(9),
            new[]
            {
                new FlightRotationPlan("ROT-1801", "HL1801", "AT1801", "AT1802", TimeSpan.FromHours(6), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(50), 35, aircraftTypeId: "B738"),
                new FlightRotationPlan("ROT-1802", "HL1802", "AT1811", "AT1812", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(5), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(55), 35, aircraftTypeId: "B738"),
            },
            new[]
            {
                new StandDefinition("R1", StandType.Remote),
                new StandDefinition("R2", StandType.Remote),
            },
            new[]
            {
                new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35),
            },
            new BusFleetDefinition(1, 8));

        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(31), scenario, sink);

        simulation.Run(SimulationSpeed.OneX);

        Assert.Contains(sink.Records, record =>
            record.Type == "TaxiHold" &&
            GetField(record, "reason") == "BusQueue" &&
            GetNumber(record, "queuePosition") >= 1);
        Assert.Contains(sink.Records, record => record.Type == "BusDispatched" && GetField(record, "phase") == "deplaning");
        Assert.Contains(sink.Records, record => record.Type == "BusReturned" && GetField(record, "phase") == "boarding");
        Assert.Contains(sink.Records, record => record.Type == "BusQueueChanged" && GetNumber(record, "fleetCount") == 1);
        Assert.Contains(sink.Records, record =>
            record.Type == "SatisfactionChanged" &&
            GetField(record, "flight") == "AT1812" &&
            GetNumber(record, "delayMin") > 0);
    }

    [Fact]
    public void WidebodyRemoteStandConsumesSixTripsAndCausesHeavyDelay()
    {
        var scenario = new AirportScenario(
            "widebody-bus-jam",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(10),
            new[]
            {
                new FlightRotationPlan("ROT-1811", "HL1811", "AT1821", "AT1822", TimeSpan.FromHours(6), TimeSpan.FromHours(7) + TimeSpan.FromMinutes(10), 60, aircraftTypeId: "B772"),
            },
            new[]
            {
                new StandDefinition("R1", StandType.Remote),
            },
            new[]
            {
                new AircraftTypeDefinition("B772", AircraftSizeClass.Wide, 340, 60),
            },
            new BusFleetDefinition(1, 8));

        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(37), scenario, sink);

        simulation.Run(SimulationSpeed.OneX);

        Assert.Equal(12, sink.Records.Count(record =>
            record.Type == "BusReturned" &&
            GetField(record, "rotationId") == "ROT-1811"));
        Assert.Contains(sink.Records, record =>
            record.Type == "SatisfactionChanged" &&
            GetField(record, "flight") == "AT1822" &&
            GetNumber(record, "delayMin") >= 30 &&
            GetNumber(record, "remotePenalty") == 3);
    }

    [Fact]
    public void BusFleetModelRemainsDeterministicWithSameSeed()
    {
        var scenario = new AirportScenario(
            "bus-deterministic",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(9),
            new[]
            {
                new FlightRotationPlan("ROT-1821", "HL1821", "AT1831", "AT1832", TimeSpan.FromHours(6), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(50), 35, aircraftTypeId: "B738"),
                new FlightRotationPlan("ROT-1822", "HL1822", "AT1841", "AT1842", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(5), TimeSpan.FromHours(7), 35, aircraftTypeId: "B772"),
            },
            new[]
            {
                new StandDefinition("R1", StandType.Remote),
                new StandDefinition("R2", StandType.Remote),
            },
            new[]
            {
                new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35),
                new AircraftTypeDefinition("B772", AircraftSizeClass.Wide, 340, 60),
            },
            new BusFleetDefinition(2, 8));

        var firstRun = RunScenario(scenario, 20260705);
        var secondRun = RunScenario(scenario, 20260705);

        Assert.Equal(firstRun, secondRun);
        Assert.Contains(firstRun, line => line.Contains("\"type\":\"BusDispatched\""));
        Assert.Contains(firstRun, line => line.Contains("\"type\":\"BusReturned\""));
    }

    private static IReadOnlyList<string> RunScenario(AirportScenario scenario, int seed)
    {
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(
            new ManualSimClock(scenario.StartTime),
            new SeededRng(seed),
            scenario,
            sink);

        simulation.Run(SimulationSpeed.OneX);
        return sink.JsonLines;
    }

    private static string? GetField(SimEventRecord record, string name)
    {
        return record.Fields.FirstOrDefault(field => field.Name == name)?.ToDisplayString();
    }

    private static int GetNumber(SimEventRecord record, string name)
    {
        return int.Parse(GetField(record, name) ?? "0");
    }
}
