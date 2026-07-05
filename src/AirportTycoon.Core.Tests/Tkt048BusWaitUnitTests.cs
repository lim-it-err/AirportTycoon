using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Simulation;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt048BusWaitUnitTests
{
    [Fact]
    public void BusQueueExpectedWaitUsesMinutesUntilEstimatedBusCompletion()
    {
        var scenario = CreateWidebodyRemoteScenario();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(4801), scenario, new InMemorySimEventSink());

        AdvanceByMinutes(simulation, 99);
        var departure = simulation.GetBoardSnapshot().Flights.Single(flight => flight.FlightNumber == "BX4802");

        Assert.Equal("BusQueue", departure.WaitingReason);
        Assert.NotNull(departure.ExpectedWaitMinutes);
        Assert.InRange(departure.ExpectedWaitMinutes!.Value, 1, 60);
        Assert.InRange(departure.DelayPenalty, 0, 20);
        Assert.True(departure.SatisfactionScore > 60);
    }

    [Fact]
    public void BusQueueSatisfactionDelayStaysWithinActualCompletionRange()
    {
        var scenario = CreateWidebodyRemoteScenario();
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(4802), scenario, sink);

        simulation.Run(SimulationSpeed.OneX);

        var satisfaction = sink.Records.Single(record =>
            record.Type == "SatisfactionChanged" &&
            GetField(record, "flight") == "BX4802");

        Assert.InRange(GetNumber(satisfaction, "delayMin"), 20, 40);
        Assert.InRange(GetNumber(satisfaction, "delayPenalty"), 4, 8);
        Assert.True(GetNumber(satisfaction, "score") > 70);
    }

    private static AirportScenario CreateWidebodyRemoteScenario()
    {
        return new AirportScenario(
            "tkt-048-bus-wait-units",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(10),
            new[]
            {
                new FlightRotationPlan("ROT-4801", "HL4801", "BX4801", "BX4802", TimeSpan.FromHours(6), TimeSpan.FromHours(7) + TimeSpan.FromMinutes(10), 60, aircraftTypeId: "B772"),
            },
            new[] { new StandDefinition("R1", StandType.Remote) },
            new[] { new AircraftTypeDefinition("B772", AircraftSizeClass.Wide, 340, 60) },
            new BusFleetDefinition(1, 8));
    }

    private static void AdvanceByMinutes(M0Simulation simulation, int minutes)
    {
        for (var index = 0; index < minutes; index++)
        {
            simulation.AdvanceBy(TimeSpan.FromMinutes(1));
        }
    }

    private static string? GetField(SimEventRecord record, string name)
    {
        return record.Fields.FirstOrDefault(field => string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase))?.ToDisplayString();
    }

    private static int GetNumber(SimEventRecord record, string name)
    {
        return int.Parse(GetField(record, name) ?? "0");
    }
}
