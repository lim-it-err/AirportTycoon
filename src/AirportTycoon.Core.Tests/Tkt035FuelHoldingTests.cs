using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt035FuelHoldingTests
{
    [Fact]
    public void ArrivalReassignBeyondHoldingBudgetIsRejected()
    {
        var scenario = CreateScenario("fuel-reassign", holdingBudgetMinutes: 10);
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(3501), scenario, sink);

        var preview = simulation.PreviewReassignDeep("KE3501", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(15));
        var result = simulation.ReassignSlotDeep("KE3501", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(15));

        Assert.False(preview.CanApply);
        Assert.Equal("연료 부족", preview.RejectionReason);
        Assert.False(result.Applied);
        Assert.Equal("연료 부족", result.RejectionReason);
        Assert.Contains(preview.AffectedFlights, flight =>
            flight.FlightNumber == "KE3501" &&
            flight.HoldingDelayMinutes == 15 &&
            flight.HoldingBudgetMinutes == 10 &&
            flight.IsFuelExceeded);
        Assert.Contains(sink.Records, record =>
            record.Type.EndsWith("Rejected", StringComparison.OrdinalIgnoreCase) &&
            GetField(record, "reason") == "연료 부족");
    }

    [Fact]
    public void ShiftRotationBeyondHoldingBudgetIsRejected()
    {
        var scenario = CreateScenario("fuel-shift", holdingBudgetMinutes: 10);
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(3502), scenario, new InMemorySimEventSink());

        var result = simulation.ShiftRotationDeep("ROT-3501", 15);

        Assert.False(result.Applied);
        Assert.Equal("연료 부족", result.RejectionReason);
        Assert.Contains(result.AffectedFlights, flight => flight.FlightNumber == "KE3501" && flight.IsFuelExceeded);
    }

    [Fact]
    public void FuelWarningAndEmergencyAreEmittedFromInboundDelay()
    {
        var warningScenario = CreateScenario("fuel-warning", holdingBudgetMinutes: 10, lateInboundDelayMinutes: 9);
        var warningSink = new InMemorySimEventSink();
        var warningSimulation = new M0Simulation(new ManualSimClock(warningScenario.StartTime), new SeededRng(3503), warningScenario, warningSink);

        warningSimulation.AdvanceBy(TimeSpan.FromMinutes(5));

        Assert.Contains(warningSink.Records, record =>
            record.Type == "FuelEmergencyWarning" &&
            GetField(record, "level") == "WARN" &&
            GetNumber(record, "remainingMin") == 1);
        Assert.DoesNotContain(warningSink.Records, record => record.Type == "FuelEmergencyDeclared");

        var emergencyScenario = CreateScenario("fuel-emergency", holdingBudgetMinutes: 10, lateInboundDelayMinutes: 11);
        var emergencySink = new InMemorySimEventSink();
        var emergencySimulation = new M0Simulation(new ManualSimClock(emergencyScenario.StartTime), new SeededRng(3504), emergencyScenario, emergencySink);

        emergencySimulation.AdvanceBy(TimeSpan.FromMinutes(5));

        Assert.Contains(emergencySink.Records, record =>
            record.Type == "FuelEmergencyDeclared" &&
            GetField(record, "level") == "ERROR" &&
            GetNumber(record, "holdingMin") == 11 &&
            GetNumber(record, "reputationDelta") < 0);
    }

    [Fact]
    public void FuelWarningCanBeAvoidedByPullingArrivalBackToEta()
    {
        var scenario = CreateScenario("fuel-avoid-warning", holdingBudgetMinutes: 10);
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(3506), scenario, sink);

        var riskyMove = simulation.ReassignSlotDeep("KE3501", TimeSpan.FromHours(6) + TimeSpan.FromMinutes(10));
        var recoveryMove = simulation.ReassignSlotDeep("KE3501", TimeSpan.FromHours(6));
        simulation.AdvanceBy(TimeSpan.Zero);

        Assert.True(riskyMove.Applied);
        Assert.True(recoveryMove.Applied);
        Assert.DoesNotContain(sink.Records, record => record.Type == "FuelEmergencyWarning");
        Assert.DoesNotContain(sink.Records, record => record.Type == "FuelEmergencyDeclared");
    }

    [Fact]
    public void FuelEmergencyStreamIsDeterministic()
    {
        var first = RunEmergencySignature();
        var second = RunEmergencySignature();

        Assert.Equal(first, second);
    }

    [Fact]
    public void ScenarioLoaderParsesHoldingBudgetMinutes()
    {
        var directory = Path.Combine(Path.GetTempPath(), "AirportTycoon-Tkt035Fuel", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "scenario.json");
            File.WriteAllText(path, """
            {
              "scenarioId": "fuel-loader",
              "runwayId": "RWY07",
              "startTime": "05:50",
              "endTime": "08:00",
              "rotations": [
                {
                  "rotationId": "ROT-LOAD-1",
                  "aircraftId": "HL3501",
                  "arrivalFlightNumber": "KE3501",
                  "departureFlightNumber": "KE3502",
                  "arrivalSlotTime": "06:00",
                  "departureSlotTime": "07:00",
                  "minimumTurnaroundMinutes": 35,
                  "holdingBudgetMinutes": 12
                }
              ]
            }
            """);

            var scenario = ReplayScenarioLoader.Load(path);

            Assert.Equal(12, scenario.Rotations.Single().HoldingBudgetMinutes);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void DaySummaryIncludesFuelEmergencyIncidentAndReputationPenalty()
    {
        var summary = new DaySummaryAggregator().AggregateLines(new[]
        {
            "{\"t\":\"06:00:00\",\"seq\":1,\"type\":\"SatisfactionChanged\",\"flight\":\"KE3502\",\"passengers\":100,\"score\":100,\"delayMin\":0,\"delayPenalty\":0,\"onboardWaitPenalty\":0,\"remotePenalty\":0}",
            "{\"t\":\"06:10:00\",\"seq\":2,\"type\":\"FuelEmergencyDeclared\",\"level\":\"ERROR\",\"flight\":\"KE3501\",\"holdingMin\":45,\"budgetMin\":35,\"remainingMin\":-10,\"reputationDelta\":-12}",
        });

        Assert.Contains(summary.Incidents, incident => incident.Title.Contains("FuelEmergencyDeclared", StringComparison.OrdinalIgnoreCase));
        Assert.True(summary.ReputationScore < 100);
    }

    private static string[] RunEmergencySignature()
    {
        var scenario = CreateScenario("fuel-determinism", holdingBudgetMinutes: 10, lateInboundDelayMinutes: 11);
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(3505), scenario, sink);

        simulation.Run(SimulationSpeed.SixteenX);

        return sink.JsonLines
            .Where(line => line.Contains("\"FuelEmergency", StringComparison.OrdinalIgnoreCase))
            .ToArray();
    }

    private static AirportScenario CreateScenario(string scenarioId, int holdingBudgetMinutes, int lateInboundDelayMinutes = 0)
    {
        return new AirportScenario(
            scenarioId,
            "RWY07",
            TimeSpan.FromHours(5) + TimeSpan.FromMinutes(50),
            TimeSpan.FromHours(8),
            new[]
            {
                new FlightRotationPlan(
                    "ROT-3501",
                    "HL3501",
                    "KE3501",
                    "KE3502",
                    TimeSpan.FromHours(6),
                    TimeSpan.FromHours(7),
                    35,
                    lateInboundTriggerTime: lateInboundDelayMinutes > 0 ? TimeSpan.FromHours(5) + TimeSpan.FromMinutes(55) : null,
                    lateInboundDelayMinutes: lateInboundDelayMinutes,
                    aircraftTypeId: "B738",
                    holdingBudgetMinutes: holdingBudgetMinutes),
            },
            new[] { new StandDefinition("G1", StandType.ContactSingle) },
            new[] { new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35) });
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
