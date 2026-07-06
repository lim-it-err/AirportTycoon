using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Replay;
using AirportTycoon.Core.Simulation;
using Xunit;

namespace AirportTycoon.Core.Tests;

public sealed class Tkt039CjuWaveDistributionTests
{
    private const int PreviousNoGateTaxiHoldFlights = 62;

    [Fact]
    public void CjuDayOneSplitsLargeWavesIntoSmallHourlyWaves()
    {
        var scenario = LoadCjuDayOne();

        Assert.Equal(100, scenario.Rotations.Count);
        Assert.Equal(200, scenario.Rotations.Count * 2);
        Assert.True(MaxHourlyArrivals(scenario) <= 10);
        Assert.True(MaxPlannedStandOccupancy(scenario) <= 11);
        Assert.Empty(DuplicateRunwaySlots(scenario));
    }

    [Fact]
    public void CjuDayOneGateTaxiHoldDropsFromPreviousPhysicalOverflowBaseline()
    {
        var scenario = LoadCjuDayOne();
        var records = RunScenario(scenario);
        var taxiHoldFlights = records
            .Where(record => record.Type == "TaxiHold" && Field(record, "reason") == "NoGateAvailable")
            .Select(record => Field(record, "flight"))
            .Where(flight => !string.IsNullOrWhiteSpace(flight))
            .Distinct()
            .Count();

        Assert.True(taxiHoldFlights < PreviousNoGateTaxiHoldFlights);
        Assert.True(taxiHoldFlights <= 5);
        Assert.Contains(records, record => record.Type == "SimulationFinished");
    }

    private static AirportScenario LoadCjuDayOne()
    {
        return ReplayScenarioLoader.Load(Path.Combine(FindRepositoryRoot(), "data", "scenarios", "cju-day1.json"));
    }

    private static IReadOnlyList<SimEventRecord> RunScenario(AirportScenario scenario)
    {
        var sink = new InMemorySimEventSink();
        var simulation = new M0Simulation(
            new ManualSimClock(scenario.StartTime),
            new SeededRng(20260705),
            scenario,
            sink);

        simulation.Run(SimulationSpeed.SixteenX);
        return sink.Records;
    }

    private static int MaxHourlyArrivals(AirportScenario scenario)
    {
        return scenario.Rotations
            .GroupBy(rotation => (int)Math.Floor(rotation.ArrivalSlotTime.TotalHours))
            .Max(group => group.Count());
    }

    private static int MaxPlannedStandOccupancy(AirportScenario scenario)
    {
        var max = 0;
        for (var time = scenario.StartTime; time <= scenario.EndTime; time += TimeSpan.FromMinutes(5))
        {
            var occupied = scenario.Rotations.Count(rotation =>
                rotation.ArrivalSlotTime <= time &&
                rotation.DepartureSlotTime.HasValue &&
                rotation.DepartureSlotTime.Value > time);
            max = Math.Max(max, occupied);
        }

        return max;
    }

    private static IReadOnlyList<string> DuplicateRunwaySlots(AirportScenario scenario)
    {
        return scenario.Rotations
            .SelectMany(rotation => new[] { rotation.ArrivalSlotTime, rotation.DepartureSlotTime })
            .Where(time => time.HasValue)
            .Select(time => time!.Value)
            .GroupBy(time => (int)time.TotalMinutes)
            .Where(group => group.Count() > 1)
            .Select(group => TimeSpan.FromMinutes(group.Key).ToString(@"hh\:mm"))
            .ToArray();
    }

    private static string? Field(SimEventRecord record, string name)
    {
        return record.Fields.FirstOrDefault(field => field.Name == name)?.ToDisplayString();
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
