using System.Text.Json;
using System.Text.Json.Nodes;

namespace AirportTycoon.Game.Runtime;

public static class CampaignScenarioOverlayBuilder
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    public static string WriteMergedScenario(string baseScenarioPath, IEnumerable<CampaignContractSaveData> contracts, string outputPath)
    {
        if (string.IsNullOrWhiteSpace(baseScenarioPath))
        {
            throw new ArgumentException("기본 시나리오 경로는 비어 있을 수 없습니다.", nameof(baseScenarioPath));
        }

        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new ArgumentException("병합 시나리오 경로는 비어 있을 수 없습니다.", nameof(outputPath));
        }

        var root = JsonNode.Parse(File.ReadAllText(baseScenarioPath))?.AsObject()
            ?? throw new InvalidOperationException("시나리오 JSON을 읽을 수 없습니다.");
        var rotations = root["rotations"] as JsonArray
            ?? throw new InvalidOperationException("시나리오 JSON에 rotations 배열이 없습니다.");

        var requiresAircraftType = ((root["stands"] as JsonArray)?.Count ?? 0) > 0 ||
            rotations.OfType<JsonObject>().Any(rotation => rotation["aircraftType"] is not null);
        var existingCount = rotations.Count;
        foreach (var contract in contracts.Where(contract => contract.RemainingDays > 0))
        {
            AddContractRotations(rotations, contract, existingCount, requiresAircraftType);
            existingCount += contract.RoundTripsPerDay;
        }

        root["scenarioId"] = $"{root["scenarioId"]?.GetValue<string>() ?? "scenario"}-campaign";

        var directory = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(outputPath, root.ToJsonString(JsonOptions));
        return outputPath;
    }

    private static void AddContractRotations(JsonArray rotations, CampaignContractSaveData contract, int baseIndex, bool includeAircraftType)
    {
        var preferredArrival = ParseTime(contract.PreferredArrivalTime) + TimeSpan.FromMinutes(contract.TimeOffsetMinutes);
        for (var index = 0; index < Math.Max(1, contract.RoundTripsPerDay); index++)
        {
            var arrival = ClampTime(preferredArrival + TimeSpan.FromMinutes(index * 30), new TimeSpan(5, 30, 0), new TimeSpan(21, 30, 0));
            var departure = arrival + TimeSpan.FromMinutes(45);
            var flightBase = 9000 + (index * 2) + baseIndex + Math.Abs(contract.ContractId.GetHashCode(StringComparison.OrdinalIgnoreCase) % 500);
            var rotation = new JsonObject
            {
                ["rotationId"] = $"{contract.ContractId}-R{index + 1}",
                ["aircraftId"] = $"HL-C{flightBase}",
                ["arrivalFlightNumber"] = $"{contract.AirlineCode}{flightBase}",
                ["departureFlightNumber"] = $"{contract.AirlineCode}{flightBase + 1}",
                ["arrivalSlotTime"] = arrival.ToString(@"hh\:mm"),
                ["departureSlotTime"] = departure.ToString(@"hh\:mm"),
                ["minimumTurnaroundMinutes"] = 35,
                ["loadFactor"] = 0.9d,
            };
            if (includeAircraftType)
            {
                rotation["aircraftType"] = "B738";
            }

            rotations.Add(rotation);
        }
    }

    private static TimeSpan ParseTime(string value)
    {
        return TimeSpan.TryParseExact(value, @"hh\:mm", null, out var result)
            ? result
            : new TimeSpan(9, 0, 0);
    }

    private static TimeSpan ClampTime(TimeSpan value, TimeSpan min, TimeSpan max)
    {
        if (value < min)
        {
            return min;
        }

        return value > max ? max : value;
    }
}
