using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Simulation;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt005SimulationTests
{
    [Fact]
    public void DelayInjectionAndReassignResolveRotationChain()
    {
        var scenario = CreateDelayScenario();
        var sink = new InMemorySimEventSink();
        var clock = new ManualSimClock(scenario.StartTime);
        var simulation = new M0Simulation(clock, new SeededRng(42), scenario, sink);

        simulation.AdvanceBy(TimeSpan.FromMinutes(10));
        var preview = simulation.PreviewReassign("AT7002", TimeSpan.FromHours(7));
        var result = simulation.ReassignSlot("AT7002", TimeSpan.FromHours(7));
        simulation.Run(SimulationSpeed.OneX);

        Assert.True(preview.CanApply);
        Assert.True(result.Applied);
        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"DelayInjected\"") && line.Contains("\"flight\":\"AT7001\"") && line.Contains("\"deltaMin\":20"));
        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"TurnAroundWarning\"") && line.Contains("\"departureFlight\":\"AT7002\""));
        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"SlotReassigned\"") && line.Contains("\"flight\":\"AT7002\"") && line.Contains("\"slot\":\"07:00\""));
        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"AircraftDeparted\"") && line.Contains("\"flight\":\"AT7002\"") && line.Contains("\"t\":\"07:00:00\""));
    }

    [Fact]
    public void PreviewMatchesAppliedReassignResult()
    {
        var scenario = CreateDelayScenario();
        var sink = new InMemorySimEventSink();
        var clock = new ManualSimClock(scenario.StartTime);
        var simulation = new M0Simulation(clock, new SeededRng(7), scenario, sink);

        simulation.AdvanceBy(TimeSpan.FromMinutes(10));
        var preview = simulation.PreviewReassign("AT7002", TimeSpan.FromHours(7));
        var result = simulation.ReassignSlot("AT7002", TimeSpan.FromHours(7));

        Assert.Equal(preview.CanApply, result.Applied);
        Assert.Equal(preview.RejectionReason, result.RejectionReason);
        Assert.Equal(preview.AffectedFlights.Count, result.AffectedFlights.Count);
        Assert.Equal(preview.AffectedFlights[0].FlightNumber, result.AffectedFlights[0].FlightNumber);
        Assert.Equal(preview.AffectedFlights[0].DelayDeltaMinutes, result.AffectedFlights[0].DelayDeltaMinutes);
        Assert.Equal(preview.AffectedFlights[0].PredictedDelayMinutes, result.AffectedFlights[0].PredictedDelayMinutes);
        Assert.Equal(preview.AffectedFlights[1].FlightNumber, result.AffectedFlights[1].FlightNumber);
        Assert.Equal(preview.AffectedFlights[1].DelayDeltaMinutes, result.AffectedFlights[1].DelayDeltaMinutes);
        Assert.Equal(preview.AffectedFlights[1].PredictedDelayMinutes, result.AffectedFlights[1].PredictedDelayMinutes);
    }

    [Fact]
    public void OccupiedSlotReassignIsRejectedAndEmitsErrorEvent()
    {
        var scenario = new AirportScenario(
            "occupied-slot",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(9),
            new[]
            {
                new FlightRotationPlan("ROT-801", "HL8001", "AT8001", "AT8002", TimeSpan.FromHours(6), TimeSpan.FromHours(7), 35),
                new FlightRotationPlan("ROT-802", "HL8002", "AT8003", "AT8004", TimeSpan.FromHours(6.5), TimeSpan.FromHours(7.5), 35),
            });

        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(11), scenario, sink);

        var result = simulation.ReassignSlot("AT8002", TimeSpan.FromHours(7.5));

        Assert.False(result.Applied);
        Assert.NotNull(result.RejectionReason);
        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"SlotAssignmentRejected\"") && line.Contains("\"level\":\"ERROR\"") && line.Contains("\"flight\":\"AT8002\""));
    }

    private static AirportScenario CreateDelayScenario()
    {
        return new AirportScenario(
            "tkt005-delay",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(8),
            new[]
            {
                new FlightRotationPlan(
                    "ROT-700",
                    "HL7001",
                    "AT7001",
                    "AT7002",
                    TimeSpan.FromHours(6),
                    TimeSpan.FromHours(6.5),
                    minimumTurnaroundMinutes: 35,
                    lateInboundTriggerTime: TimeSpan.FromHours(6) + TimeSpan.FromMinutes(10),
                    lateInboundDelayMinutes: 20,
                    lateInboundReason: "LateInbound"),
            });
    }
}
