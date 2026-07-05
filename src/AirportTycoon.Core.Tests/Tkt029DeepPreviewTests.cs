using System.Diagnostics;
using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Simulation;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt029DeepPreviewTests
{
    [Fact]
    public void DeepShiftPropagatesSameAircraftRotationsToCurfewThreat()
    {
        var scenario = CreateShuttleScenario();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(2901), scenario, new InMemorySimEventSink());

        var preview = simulation.PreviewShiftRotationDeep("ROT-2901", 20);

        Assert.True(preview.CanApply);
        Assert.Contains(preview.AffectedFlights, flight => flight.FlightNumber == "AT2911" && flight.DelayDeltaMinutes == 20 && flight.PredictedDelayMinutes == 20);
        Assert.Contains(preview.AffectedFlights, flight => flight.FlightNumber == "AT2912" && flight.DelayDeltaMinutes == 15 && flight.PredictedDelayMinutes == 15);
        Assert.Contains(preview.AffectedFlights, flight => flight.FlightNumber == "AT2922" && flight.DelayDeltaMinutes == 10 && flight.PredictedDelayMinutes == 10 && flight.IsCurfewThreat);
    }

    [Fact]
    public void DeepPreviewMatchesAppliedDeepShiftResult()
    {
        var scenario = CreateShuttleScenario();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(2902), scenario, new InMemorySimEventSink());

        var preview = simulation.PreviewShiftRotationDeep("ROT-2901", 20);
        var result = simulation.ShiftRotationDeep("ROT-2901", 20);
        var snapshot = simulation.GetBoardSnapshot();

        Assert.True(result.Applied);
        AssertAffectedEqual(preview.AffectedFlights, result.AffectedFlights);
        Assert.Contains(snapshot.Flights, flight => flight.FlightNumber == "AT2901" && flight.SlotTime == TimeSpan.FromHours(6) + TimeSpan.FromMinutes(20));
        Assert.Contains(snapshot.Flights, flight => flight.FlightNumber == "AT2902" && flight.SlotTime == TimeSpan.FromHours(7));
        Assert.Contains(snapshot.Flights, flight => flight.FlightNumber == "AT2911" && flight.DelayMinutes == 20);
        Assert.Contains(snapshot.Flights, flight => flight.FlightNumber == "AT2922" && flight.DelayMinutes == 10);
    }

    [Fact]
    public void DeepReassignPushesOccupiedSlotCascade()
    {
        var scenario = new AirportScenario(
            "deep-slot-cascade",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(8),
            new[]
            {
                new FlightRotationPlan("ROT-2931", "HL2931", "AT2931", "AT2932", TimeSpan.FromHours(6), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(40), 35),
                new FlightRotationPlan("ROT-2932", "HL2932", "AT2933", "AT2934", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(45), TimeSpan.FromHours(7) + TimeSpan.FromMinutes(30), 35),
                new FlightRotationPlan("ROT-2933", "HL2933", "AT2935", "AT2936", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(50), TimeSpan.FromHours(7) + TimeSpan.FromMinutes(40), 35),
            });
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(2903), scenario, sink);

        var preview = simulation.PreviewReassignDeep("AT2932", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(45));
        var result = simulation.ReassignSlotDeep("AT2932", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(45));
        var snapshot = simulation.GetBoardSnapshot();

        Assert.True(preview.CanApply);
        Assert.True(result.Applied);
        AssertAffectedEqual(preview.AffectedFlights, result.AffectedFlights);
        Assert.Contains(snapshot.Flights, flight => flight.FlightNumber == "AT2932" && flight.SlotTime == TimeSpan.FromHours(6) + TimeSpan.FromMinutes(45));
        Assert.Contains(snapshot.Flights, flight => flight.FlightNumber == "AT2933" && flight.SlotTime == TimeSpan.FromHours(6) + TimeSpan.FromMinutes(50));
        Assert.Contains(snapshot.Flights, flight => flight.FlightNumber == "AT2935" && flight.SlotTime == TimeSpan.FromHours(6) + TimeSpan.FromMinutes(55));
        Assert.Contains(sink.Records, record => record.Type == "SlotCascadeShifted");
    }

    [Fact]
    public void DeepPreviewRemainsDeterministic()
    {
        var first = PreviewSignature();
        var second = PreviewSignature();

        Assert.Equal(first, second);
    }

    [Fact]
    public void DeepPreviewStaysResponsiveForOneHundredFlights()
    {
        var scenario = CreateLargeScenario(50);
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(2904), scenario, new InMemorySimEventSink());
        var stopwatch = Stopwatch.StartNew();
        var previewCount = 0;

        for (var slot = scenario.StartTime; slot <= scenario.EndTime; slot += TimeSpan.FromMinutes(5))
        {
            _ = simulation.PreviewReassignDeep("ATX00002", slot);
            previewCount++;
        }

        stopwatch.Stop();
        Assert.True(previewCount >= 200);
        Assert.True(stopwatch.ElapsedMilliseconds < 5000, $"100편급 Deep 프리뷰 {previewCount}회가 {stopwatch.ElapsedMilliseconds}ms 걸렸습니다.");
    }

    private static string[] PreviewSignature()
    {
        var scenario = CreateShuttleScenario();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(2905), scenario, new InMemorySimEventSink());
        return simulation.PreviewShiftRotationDeep("ROT-2901", 20)
            .AffectedFlights
            .Select(flight => $"{flight.FlightNumber}:{flight.DelayDeltaMinutes}:{flight.PredictedDelayMinutes}:{flight.IsCurfewThreat}")
            .ToArray();
    }

    private static AirportScenario CreateShuttleScenario()
    {
        return new AirportScenario(
            "deep-shuttle",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(9) + TimeSpan.FromMinutes(25),
            new[]
            {
                new FlightRotationPlan("ROT-2901", "HL2901", "AT2901", "AT2902", TimeSpan.FromHours(6), TimeSpan.FromHours(6) + TimeSpan.FromMinutes(40), 35),
                new FlightRotationPlan("ROT-2902", "HL2901", "AT2911", "AT2912", TimeSpan.FromHours(7) + TimeSpan.FromMinutes(20), TimeSpan.FromHours(8), 35),
                new FlightRotationPlan("ROT-2903", "HL2901", "AT2921", "AT2922", TimeSpan.FromHours(8) + TimeSpan.FromMinutes(40), TimeSpan.FromHours(9) + TimeSpan.FromMinutes(20), 35),
            });
    }

    private static AirportScenario CreateLargeScenario(int rotationCount)
    {
        var rotations = Enumerable.Range(0, rotationCount)
            .Select(index =>
            {
                var arrival = TimeSpan.FromHours(6) + TimeSpan.FromMinutes(index * 10);
                return new FlightRotationPlan(
                    $"ROT-X{index:0000}",
                    $"HLX{index:0000}",
                    $"ATX{index:0000}1",
                    $"ATX{index:0000}2",
                    arrival,
                    arrival + TimeSpan.FromMinutes(5),
                    5);
            })
            .ToArray();

        return new AirportScenario(
            "deep-large",
            "RWY07",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(23),
            rotations);
    }

    private static void AssertAffectedEqual(IReadOnlyList<ReassignAffectedFlight> expected, IReadOnlyList<ReassignAffectedFlight> actual)
    {
        Assert.Equal(expected.Count, actual.Count);
        for (var index = 0; index < expected.Count; index++)
        {
            Assert.Equal(expected[index].FlightNumber, actual[index].FlightNumber);
            Assert.Equal(expected[index].DelayDeltaMinutes, actual[index].DelayDeltaMinutes);
            Assert.Equal(expected[index].PredictedDelayMinutes, actual[index].PredictedDelayMinutes);
            Assert.Equal(expected[index].IsCurfewThreat, actual[index].IsCurfewThreat);
        }
    }
}
