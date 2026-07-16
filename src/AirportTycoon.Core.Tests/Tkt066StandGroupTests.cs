using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt066StandGroupTests
{
    [Fact]
    public void PlannerKeepsSingleGroupAsPlainStandRows()
    {
        var rows = StandGroupBoardPlanner.BuildRows(
            new[] { "G1", "G2", "R1" },
            new[]
            {
                new StandGroupDefinition("GMP", "GMP 게이트", new[] { "G1", "G2", "R1" }),
            });

        Assert.Equal(new[] { "G1", "G2", "R1" }, rows.Select(row => row.StandId));
        Assert.All(rows, row => Assert.Equal(StandGroupBoardRowKind.Stand, row.Kind));
    }

    [Fact]
    public void PlannerCollapsesGroupIntoOneSummaryRow()
    {
        var rows = StandGroupBoardPlanner.BuildRows(
            new[] { "G1", "G2", "G3", "R1" },
            new[]
            {
                new StandGroupDefinition("T1", "T1 게이트 G1~G2", new[] { "G1", "G2" }),
                new StandGroupDefinition("T2", "T2 게이트 G3", new[] { "G3" }),
                new StandGroupDefinition("REMOTE", "리모트 R1", new[] { "R1" }),
            },
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "T1" });

        Assert.Equal(
            new[] { "T1", "T2", "G3", "REMOTE", "R1" },
            rows.Select(row => row.Kind == StandGroupBoardRowKind.Group ? row.Group!.GroupId : row.StandId));
        Assert.Equal(5, BoardLayout.CreateMinimum(rows.Count).StandCount);
    }

    [Fact]
    public void AirportLayoutLoaderParsesThreeStandGroups()
    {
        var scenario = new AirportScenario(
            "tkt-066-layout",
            "RWY14R",
            TimeSpan.FromHours(6),
            TimeSpan.FromHours(8),
            Array.Empty<FlightRotationPlan>(),
            new[]
            {
                new StandDefinition("G1", StandType.ContactSingle),
                new StandDefinition("G2", StandType.ContactSingle),
                new StandDefinition("G3", StandType.ContactSingle),
                new StandDefinition("R1", StandType.Remote),
            });
        var layoutPath = WriteLayoutJson("""
            {
              "airportId": "ICN-TEST",
              "viewport": { "width": 1920, "height": 1080 },
              "nodes": [
                { "nodeId": "RW14R-THR", "x": 0, "y": 0, "kind": "runwayEnd" },
                { "nodeId": "RW14R-EXIT", "x": 100, "y": 0, "kind": "runwayEnd" },
                { "nodeId": "STAND-G1", "x": 10, "y": 10, "kind": "stand" },
                { "nodeId": "STAND-G2", "x": 20, "y": 10, "kind": "stand" },
                { "nodeId": "STAND-G3", "x": 30, "y": 10, "kind": "stand" },
                { "nodeId": "STAND-R1", "x": 40, "y": 10, "kind": "stand" }
              ],
              "edges": [
                { "from": "RW14R-THR", "to": "RW14R-EXIT", "kind": "runway" }
              ],
              "runways": [
                { "runwayId": "RWY14R", "thresholdNode": "RW14R-THR", "exitNode": "RW14R-EXIT", "active": true }
              ],
              "standGroups": [
                { "groupId": "T1", "title": "T1 게이트 G1~G2", "standIds": ["G1", "G2"] },
                { "groupId": "T2", "title": "T2 게이트 G3", "standIds": ["G3"] },
                { "groupId": "REMOTE", "title": "리모트 R1", "standIds": ["R1"] }
              ],
              "standNodes": {
                "G1": "STAND-G1",
                "G2": "STAND-G2",
                "G3": "STAND-G3",
                "R1": "STAND-R1"
              }
            }
            """);

        var layout = AirportLayoutLoader.Load(layoutPath, scenario);

        Assert.Equal(new[] { "T1", "T2", "REMOTE" }, layout.StandGroups.Select(group => group.GroupId));
    }

    [Fact]
    public void ExistingGmpAndCjuLayoutsExposeSingleNoOpGroup()
    {
        var gmpScenario = ReplayScenarioLoader.Load(Path.Combine(FindRepositoryRoot(), "data", "scenarios", "gmp-day1.json"));
        var cjuScenario = ReplayScenarioLoader.Load(Path.Combine(FindRepositoryRoot(), "data", "scenarios", "cju-day1.json"));
        var gmp = AirportLayoutLoader.Load(
            Path.Combine(FindRepositoryRoot(), "data", "airports", "gmp-layout.json"),
            gmpScenario);
        var cju = AirportLayoutLoader.Load(
            Path.Combine(FindRepositoryRoot(), "data", "airports", "cju-layout.json"),
            cjuScenario);

        Assert.Single(gmp.StandGroups);
        Assert.Single(cju.StandGroups);
        Assert.All(StandGroupBoardPlanner.BuildRows(gmpScenario.Stands.Select(stand => stand.StandId), gmp.StandGroups), row => Assert.Equal(StandGroupBoardRowKind.Stand, row.Kind));
        Assert.All(StandGroupBoardPlanner.BuildRows(cjuScenario.Stands.Select(stand => stand.StandId), cju.StandGroups), row => Assert.Equal(StandGroupBoardRowKind.Stand, row.Kind));
    }

    private static string WriteLayoutJson(string json)
    {
        var path = Path.Combine(Path.GetTempPath(), "airporttycoon-tkt066-" + Guid.NewGuid().ToString("N") + ".json");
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
}
