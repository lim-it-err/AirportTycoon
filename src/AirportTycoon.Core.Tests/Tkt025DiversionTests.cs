using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt025DiversionTests
{
    [Fact]
    public void DiversionRequestEmitsAndAcceptAddsArrivalOnlyRotation()
    {
        var sink = new InMemorySimEventSink();
        var simulation = CreateSimulation(sink);

        simulation.StartSession(SimulationSpeed.OneX);
        simulation.AdvanceBy(TimeSpan.FromMinutes(5));

        var accept = simulation.AcceptDiversion("DIV-001");
        var snapshot = simulation.GetBoardSnapshot();
        var diversion = simulation.GetDiversionRequests().Single(request => request.Definition.RequestId == "DIV-001");

        Assert.True(accept.Applied);
        Assert.Equal(TimeSpan.FromHours(6) + TimeSpan.FromMinutes(5), accept.AssignedSlot);
        Assert.Equal(DiversionRequestStatus.Accepted, diversion.Status);
        Assert.Contains(snapshot.Flights, flight => flight.FlightNumber == "DV2501" && flight.OperationType == RunwayOperationType.Arrival);
        Assert.Contains(snapshot.Flights, flight => flight.FlightNumber == "DV2501D" && flight.OperationType == RunwayOperationType.Departure);
        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"DiversionRequested\"") && line.Contains("\"requestId\":\"DIV-001\""));
        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"DiversionAccepted\"") && line.Contains("\"revenueBonus\":2000000"));
    }

    [Fact]
    public void DiversionCanBeRejectedWithReputationPenalty()
    {
        var sink = new InMemorySimEventSink();
        var simulation = CreateSimulation(sink);

        simulation.StartSession(SimulationSpeed.OneX);
        simulation.AdvanceBy(TimeSpan.FromMinutes(5));
        var reject = simulation.RejectDiversion("DIV-001");

        Assert.True(reject.Applied);
        Assert.Equal(DiversionRequestStatus.Rejected, simulation.GetDiversionRequests().Single().Status);
        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"DiversionRejected\"") && line.Contains("\"reputationDelta\":-2"));
    }

    [Fact]
    public void DiversionAutoRejectsAtFuelDeadline()
    {
        var sink = new InMemorySimEventSink();
        var simulation = CreateSimulation(sink);

        simulation.StartSession(SimulationSpeed.OneX);
        simulation.AdvanceBy(TimeSpan.FromMinutes(20));

        Assert.Equal(DiversionRequestStatus.TimedOut, simulation.GetDiversionRequests().Single().Status);
        Assert.Contains(sink.JsonLines, line => line.Contains("\"type\":\"DiversionAutoRejected\"") && line.Contains("\"reason\":\"FuelDeadlineExpired\""));
    }

    [Fact]
    public void DiversionDecisionReplayCommandsPersistRequestId()
    {
        using var temp = new TempWorkspace();
        var replayPath = Path.Combine(temp.Root, "replay.json");
        var store = new ReplayJsonStore(replayPath, 20260705, "data/scenarios/tkt-025-diversion.json", SimulationSpeed.OneX);

        store.Record(new ReplayCommand(TimeSpan.FromHours(6) + TimeSpan.FromMinutes(5), ReplayCommandType.AcceptDiversion, requestId: "DIV-001"));
        store.Record(new ReplayCommand(TimeSpan.FromHours(6) + TimeSpan.FromMinutes(10), ReplayCommandType.RejectDiversion, requestId: "DIV-002"));

        var replay = ReplayJsonStore.Load(replayPath);

        Assert.Equal("DIV-001", replay.Commands[0].RequestId);
        Assert.Equal(ReplayCommandType.AcceptDiversion, replay.Commands[0].CommandType);
        Assert.Equal("DIV-002", replay.Commands[1].RequestId);
        Assert.Equal(ReplayCommandType.RejectDiversion, replay.Commands[1].CommandType);
    }

    [Fact]
    public void ScenarioLoaderReadsDiversionRequests()
    {
        var scenario = ReplayScenarioLoader.Load(Path.Combine(FindRepositoryRoot(), "data", "scenarios", "tkt-025-diversion.json"));

        Assert.Equal("tkt-025-diversion", scenario.ScenarioId);
        Assert.Equal(2, scenario.DiversionRequests.Count);
        Assert.Contains(scenario.DiversionRequests, request =>
            request.RequestId == "DIV-001" &&
            request.Origin == "PUS" &&
            request.FuelDeadline == TimeSpan.FromHours(6) + TimeSpan.FromMinutes(25));
    }

    [Fact]
    public void DaySummaryIncludesDiversionRevenueAndReputationDelta()
    {
        var summary = new DaySummaryAggregator().AggregateLines(new[]
        {
            "{\"seq\":1,\"t\":\"06:00:00\",\"type\":\"SimulationStarted\",\"scenario\":\"tkt-025-diversion\"}",
            "{\"seq\":2,\"t\":\"06:05:00\",\"type\":\"DiversionAccepted\",\"requestId\":\"DIV-001\",\"flight\":\"DV2501\",\"revenueBonus\":2000000,\"reputationDelta\":3}",
            "{\"seq\":3,\"t\":\"06:15:00\",\"type\":\"DiversionRejected\",\"requestId\":\"DIV-002\",\"flight\":\"DV2503\",\"reputationDelta\":-2}",
        });

        Assert.Equal(2_000_000, summary.Revenue);
        Assert.Equal(100, summary.ReputationScore);
    }

    private static M0Simulation CreateSimulation(InMemorySimEventSink sink)
    {
        var scenario = new AirportScenario(
            "tkt-025-diversion",
            "RWY14R",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(8),
            new[]
            {
                new FlightRotationPlan(
                    "ROT-2501",
                    "HL2501",
                    "AT2501",
                    "AT2502",
                    TimeSpan.FromHours(6),
                    TimeSpan.FromHours(6) + TimeSpan.FromMinutes(40),
                    35,
                    aircraftTypeId: "B738"),
            },
            aircraftTypes: new[]
            {
                new AircraftTypeDefinition("B738", AircraftSizeClass.Narrow, 189, 35),
            },
            diversionRequests: new[]
            {
                new DiversionRequestDefinition(
                    "DIV-001",
                    TimeSpan.FromHours(6) + TimeSpan.FromMinutes(5),
                    "PUS",
                    "B738",
                    174,
                    TimeSpan.FromHours(6) + TimeSpan.FromMinutes(20),
                    "DV2501",
                    "HLDV01"),
            });

        return new M0Simulation(new ManualSimClock(scenario.StartTime), new SeededRng(20260705), scenario, sink);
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

    private sealed class TempWorkspace : IDisposable
    {
        public TempWorkspace()
        {
            Root = Path.Combine(Path.GetTempPath(), "airporttycoon-tkt025-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
        }

        public string Root { get; }

        public void Dispose()
        {
            if (Directory.Exists(Root))
            {
                Directory.Delete(Root, recursive: true);
            }
        }
    }
}
