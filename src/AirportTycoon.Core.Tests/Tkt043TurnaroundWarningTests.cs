using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Simulation;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt043TurnaroundWarningTests
{
    [Fact]
    public void UnrelatedDeepShiftDoesNotReemitExistingTurnaroundWarning()
    {
        var scenario = CreateScenario();
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(4301), scenario, sink);

        var warningResult = simulation.ReassignSlotDeep("TW4301", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(10));
        var warningsBeforeUnrelatedShift = CountTurnaroundWarnings(sink, "TW4302");
        var unrelatedResult = simulation.ShiftRotationDeep("ROT-043-OTHER", 5);

        Assert.True(warningResult.Applied);
        Assert.Equal(1, warningsBeforeUnrelatedShift);
        Assert.True(unrelatedResult.Applied);
        Assert.Equal(warningsBeforeUnrelatedShift, CountTurnaroundWarnings(sink, "TW4302"));
    }

    [Fact]
    public void ChangedFlightWarningEmitsOnceWhileWarningConditionContinues()
    {
        var scenario = CreateScenario();
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(4302), scenario, sink);

        var firstResult = simulation.ReassignSlotDeep("TW4301", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(10));
        var secondResult = simulation.ReassignSlotDeep("TW4301", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(15));

        Assert.True(firstResult.Applied);
        Assert.True(secondResult.Applied);
        Assert.Equal(1, CountTurnaroundWarnings(sink, "TW4302"));
    }

    [Fact]
    public void DeepWarningScopeIsDeterministic()
    {
        var first = CreateWarningSignature(4303);
        var second = CreateWarningSignature(4303);

        Assert.Equal(first, second);
    }

    private static string[] CreateWarningSignature(int seed)
    {
        var scenario = CreateScenario();
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(seed), scenario, sink);

        _ = simulation.ReassignSlotDeep("TW4301", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(10));
        _ = simulation.ShiftRotationDeep("ROT-043-OTHER", 5);

        return sink.JsonLines.Where(line => line.Contains("\"type\":\"TurnAroundWarning\"")).ToArray();
    }

    private static int CountTurnaroundWarnings(InMemorySimEventSink sink, string departureFlightNumber)
    {
        return sink.JsonLines.Count(line =>
            line.Contains("\"type\":\"TurnAroundWarning\"") &&
            line.Contains($"\"departureFlight\":\"{departureFlightNumber}\""));
    }

    private static AirportScenario CreateScenario()
    {
        return new AirportScenario(
            "tkt-043-turnaround-warning-scope",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(9),
            new[]
            {
                new FlightRotationPlan(
                    "ROT-043-WARN",
                    "HL4301",
                    "TW4301",
                    "TW4302",
                    TimeSpan.FromHours(6),
                    TimeSpan.FromHours(6) + TimeSpan.FromMinutes(40),
                    35),
                new FlightRotationPlan(
                    "ROT-043-OTHER",
                    "HL4302",
                    "TW4311",
                    "TW4312",
                    TimeSpan.FromHours(7) + TimeSpan.FromMinutes(20),
                    TimeSpan.FromHours(8),
                    35),
            });
    }
}
