using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Simulation;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt047RemoteStandPenaltyTests
{
    private const string RemotePenaltyReason = "리모트 — 버스 +10분";

    [Fact]
    public void NarrowbodyRemoteStandAddsBusPenaltyToReadyTime()
    {
        var scenario = CreateScenario(
            "narrow-remote-penalty",
            new StandDefinition("R1", StandType.Remote),
            new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35));
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(4701), scenario, sink);

        simulation.Run(SimulationSpeed.OneX);

        Assert.Contains(sink.JsonLines, line =>
            line.Contains("\"type\":\"StandAssigned\"") &&
            line.Contains("\"stand\":\"R1\"") &&
            line.Contains("\"penaltyMin\":10"));
        Assert.Contains(sink.JsonLines, line =>
            line.Contains("\"type\":\"ReadyForDeparture\"") &&
            line.Contains("\"t\":\"06:45:00\"") &&
            line.Contains("\"penaltyMin\":10"));
    }

    [Fact]
    public void StandPreviewAndReassignExposeRemoteBusPenaltyReason()
    {
        var scenario = CreateScenario(
            "narrow-remote-preview",
            new[]
            {
                new StandDefinition("G1", StandType.ContactSingle),
                new StandDefinition("R1", StandType.Remote),
            },
            new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35));
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(4702), scenario, new InMemorySimEventSink());

        var contactPreview = simulation.PreviewStandReassign("AT4702", "G1");
        var remotePreview = simulation.PreviewStandReassign("AT4702", "R1");
        var result = simulation.ReassignStand("AT4702", "R1");

        Assert.True(contactPreview.CanApply);
        Assert.Equal(0, contactPreview.PenaltyMinutes);
        Assert.Null(contactPreview.PenaltyReason);
        Assert.True(remotePreview.CanApply);
        Assert.Equal(10, remotePreview.PenaltyMinutes);
        Assert.Equal(RemotePenaltyReason, remotePreview.PenaltyReason);
        Assert.True(result.Applied);
        Assert.Equal(10, result.PenaltyMinutes);
        Assert.Equal(RemotePenaltyReason, result.PenaltyReason);
    }

    [Fact]
    public void WidebodyCompatibilityPenaltyTableStaysIntact()
    {
        var scenario = CreateScenario(
            "wide-penalty-table",
            new[]
            {
                new StandDefinition("G1", StandType.ContactSingle),
                new StandDefinition("R1", StandType.Remote),
            },
            new AircraftTypeDefinition("B772", AircraftSizeClass.Wide, 340, 60));
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(4703), scenario, new InMemorySimEventSink());

        var contactPreview = simulation.PreviewStandReassign("AT4702", "G1");
        var remotePreview = simulation.PreviewStandReassign("AT4702", "R1");

        Assert.Equal(15, contactPreview.PenaltyMinutes);
        Assert.Equal("단일 브릿지 — 대형기 +15분", contactPreview.PenaltyReason);
        Assert.Equal(10, remotePreview.PenaltyMinutes);
        Assert.Equal(RemotePenaltyReason, remotePreview.PenaltyReason);
    }

    [Fact]
    public void RemotePenaltyEventStreamRemainsDeterministic()
    {
        var scenario = CreateScenario(
            "remote-penalty-determinism",
            new[]
            {
                new StandDefinition("G1", StandType.ContactSingle),
                new StandDefinition("R1", StandType.Remote),
            },
            new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35));

        var first = RunScenario(scenario);
        var second = RunScenario(scenario);

        Assert.Equal(first, second);
    }

    private static IReadOnlyList<string> RunScenario(AirportScenario scenario)
    {
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(4704), scenario, sink);

        var result = simulation.ReassignStand("AT4702", "R1");
        Assert.True(result.Applied);
        simulation.Run(SimulationSpeed.OneX);

        return sink.JsonLines;
    }

    private static AirportScenario CreateScenario(
        string scenarioId,
        StandDefinition stand,
        AircraftTypeDefinition aircraftType)
    {
        return CreateScenario(scenarioId, new[] { stand }, aircraftType);
    }

    private static AirportScenario CreateScenario(
        string scenarioId,
        IEnumerable<StandDefinition> stands,
        AircraftTypeDefinition aircraftType)
    {
        return new AirportScenario(
            scenarioId,
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(8),
            new[]
            {
                new FlightRotationPlan(
                    "ROT-4701",
                    "HL4701",
                    "AT4701",
                    "AT4702",
                    TimeSpan.FromHours(6),
                    TimeSpan.FromHours(6) + TimeSpan.FromMinutes(45),
                    aircraftType.BaseTurnaroundMinutes,
                    aircraftTypeId: aircraftType.TypeId),
            },
            stands,
            new[] { aircraftType });
    }
}
