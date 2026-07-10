using System.Globalization;
using System.Text.Json;

namespace AirportTycoon.Game.Runtime;

public sealed class DaySummaryAggregator
{
    private const int LandingFee = 1_200_000;
    private const int OnTimeBonus = 250_000;
    private const int DelayCompensationPerMinute = 25_000;
    private const int CurfewPenalty = 8_000_000;

    public DaySummary AggregateFile(string simLogPath)
    {
        return AggregateFile(simLogPath, Array.Empty<CampaignContractSaveData>());
    }

    public DaySummary AggregateFile(string simLogPath, IEnumerable<CampaignContractSaveData> contracts)
    {
        if (string.IsNullOrWhiteSpace(simLogPath))
        {
            throw new ArgumentException("sim.jsonl 경로는 비어 있을 수 없습니다.", nameof(simLogPath));
        }

        using var stream = new FileStream(simLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        var lines = new List<string>();
        while (reader.ReadLine() is { } line)
        {
            lines.Add(line);
        }

        return AggregateLines(lines, contracts);
    }

    public DaySummary AggregateLines(IEnumerable<string> lines)
    {
        return AggregateLines(lines, Array.Empty<CampaignContractSaveData>());
    }

    public DaySummary AggregateLines(IEnumerable<string> lines, IEnumerable<CampaignContractSaveData> contracts)
    {
        var bonusByAirline = contracts
            .Where(contract => contract.RemainingDays > 0)
            .GroupBy(contract => contract.AirlineCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.Sum(contract => Math.Max(0, contract.RevenueBonusPerDeparture)),
                StringComparer.OrdinalIgnoreCase);
        var scenarioId = string.Empty;
        var plannedDepartureSlots = new Dictionary<string, TimeSpan>(StringComparer.OrdinalIgnoreCase);
        var actualDepartureTimes = new Dictionary<string, TimeSpan>(StringComparer.OrdinalIgnoreCase);
        var satisfactionByFlight = new Dictionary<string, SatisfactionRecord>(StringComparer.OrdinalIgnoreCase);
        var sizeClassByFlight = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var incidents = new List<DaySummaryIncident>();
        var reassignmentCount = 0;
        var savedDelayMinutes = 0;
        var diversionRevenueBonus = 0;
        var reputationAdjustment = 0;

        foreach (var line in lines.Where(line => !string.IsNullOrWhiteSpace(line)))
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            var time = ReadTime(root, "t") ?? TimeSpan.Zero;
            var type = ReadString(root, "type");
            scenarioId = ReadString(root, "scenario") ?? scenarioId;

            if (string.Equals(type, "SlotAssigned", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(ReadString(root, "operation"), "Departure", StringComparison.OrdinalIgnoreCase))
            {
                var flight = ReadString(root, "flight");
                var slot = ReadTime(root, "slot");
                if (!string.IsNullOrWhiteSpace(flight) && slot.HasValue && !plannedDepartureSlots.ContainsKey(flight))
                {
                    plannedDepartureSlots[flight] = slot.Value;
                }
            }
            else if (string.Equals(type, "AircraftDeparted", StringComparison.OrdinalIgnoreCase))
            {
                var flight = ReadString(root, "flight");
                if (!string.IsNullOrWhiteSpace(flight))
                {
                    actualDepartureTimes[flight] = time;
                    sizeClassByFlight[flight] = ReadString(root, "sizeClass") ?? string.Empty;
                }
            }
            else if (string.Equals(type, "SatisfactionChanged", StringComparison.OrdinalIgnoreCase))
            {
                var flight = ReadString(root, "flight");
                if (!string.IsNullOrWhiteSpace(flight))
                {
                    satisfactionByFlight[flight] = new SatisfactionRecord(
                        ReadInt(root, "score"),
                        ReadInt(root, "delayMin"),
                        ReadInt(root, "delayPenalty"),
                        ReadInt(root, "onboardWaitPenalty"),
                        ReadInt(root, "remotePenalty"));
                }
            }
            else if (string.Equals(type, "SlotReassigned", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(type, "StandAssigned", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(type, "SlotReassigned", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ReadString(root, "mode"), "Manual", StringComparison.OrdinalIgnoreCase))
                {
                    reassignmentCount++;
                    savedDelayMinutes += Math.Max(0, ReadInt(root, "savedDelayMin"));
                }
            }
            else if (string.Equals(type, "DiversionAccepted", StringComparison.OrdinalIgnoreCase))
            {
                diversionRevenueBonus += Math.Max(0, ReadInt(root, "revenueBonus"));
                reputationAdjustment += ReadInt(root, "reputationDelta");
            }
            else if (string.Equals(type, "DiversionRejected", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(type, "DiversionAutoRejected", StringComparison.OrdinalIgnoreCase))
            {
                reputationAdjustment += ReadInt(root, "reputationDelta");
            }
            else if (string.Equals(type, "FuelEmergencyDeclared", StringComparison.OrdinalIgnoreCase))
            {
                reputationAdjustment += ReadInt(root, "reputationDelta");
            }
            else if (string.Equals(type, "CurfewViolation", StringComparison.OrdinalIgnoreCase))
            {
                reputationAdjustment += ReadInt(root, "reputationDelta");
            }

            var level = ReadString(root, "level");
            if (string.Equals(level, "WARN", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(level, "ERROR", StringComparison.OrdinalIgnoreCase))
            {
                incidents.Add(new DaySummaryIncident(time, BuildIncidentTitle(type, root), level!));
            }
        }

        var departureDelays = actualDepartureTimes
            .Where(item => plannedDepartureSlots.ContainsKey(item.Key))
            .Select(item => Math.Max(0, (int)Math.Ceiling((item.Value - plannedDepartureSlots[item.Key]).TotalMinutes)))
            .ToArray();
        var departureCount = departureDelays.Length;
        var onTimeCount = departureDelays.Count(delay => delay <= 15);
        var otpPercent = departureCount == 0 ? 100 : (int)Math.Round(onTimeCount * 100.0d / departureCount, MidpointRounding.AwayFromZero);
        var averageDelay = departureCount == 0 ? 0.0d : Math.Round(departureDelays.Average(), 1);
        var maximumDelay = departureCount == 0 ? 0 : departureDelays.Max();
        var curfewViolations = incidents.Count(incident => incident.Title.Contains("커퓨", StringComparison.OrdinalIgnoreCase) || incident.Title.Contains("Curfew", StringComparison.OrdinalIgnoreCase));
        var averageSatisfaction = satisfactionByFlight.Count == 0 ? 100 : (int)Math.Round(satisfactionByFlight.Values.Average(record => record.Score), MidpointRounding.AwayFromZero);
        var landingFees = actualDepartureTimes.Keys.Sum(flight => GetLandingFee(sizeClassByFlight.TryGetValue(flight, out var sizeClass) ? sizeClass : string.Empty));
        var contractRevenueBonus = actualDepartureTimes.Keys.Sum(flight =>
            bonusByAirline.TryGetValue(ExtractAirlineCode(flight), out var bonus) ? bonus : 0);
        var revenue = landingFees
            + onTimeCount * OnTimeBonus
            - departureDelays.Sum(delay => delay * DelayCompensationPerMinute)
            - curfewViolations * CurfewPenalty
            + diversionRevenueBonus
            + contractRevenueBonus;
        var reputationScore = Math.Clamp(averageSatisfaction + ((otpPercent - 80) / 4) - (curfewViolations * 5) + reputationAdjustment, 0, 100);

        var airlines = satisfactionByFlight
            .GroupBy(item => ExtractAirlineCode(item.Key), StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var average = (int)Math.Round(group.Average(item => item.Value.Score), MidpointRounding.AwayFromZero);
                return new AirlineReputationSummary(group.Key, average, group.Count(), BuildAirlineBand(average));
            })
            .OrderBy(item => item.AirlineCode, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new DaySummary(
            scenarioId,
            departureCount,
            otpPercent,
            averageDelay,
            maximumDelay,
            curfewViolations,
            averageSatisfaction,
            revenue,
            reassignmentCount,
            savedDelayMinutes,
            reputationScore,
            BuildReputationGrade(reputationScore),
            incidents.OrderByDescending(incident => SeverityWeight(incident.Severity)).ThenBy(incident => incident.Time).Take(5),
            airlines);
    }

    private static string BuildIncidentTitle(string? type, JsonElement root)
    {
        var flight = ReadString(root, "flight") ?? ReadString(root, "departureFlight") ?? ReadString(root, "arrivalFlight");
        var reason = ReadString(root, "reason") ?? ReadString(root, "reasonCode");
        return string.Join(" · ", new[] { type ?? "이벤트", flight, reason }.Where(value => !string.IsNullOrWhiteSpace(value)));
    }

    private static string ExtractAirlineCode(string flightNumber)
    {
        if (string.IsNullOrWhiteSpace(flightNumber))
        {
            return "--";
        }

        if (char.IsDigit(flightNumber[0]) && flightNumber.Length >= 2)
        {
            return flightNumber[..2].ToUpperInvariant();
        }

        var letters = new string(flightNumber.TakeWhile(char.IsLetter).ToArray());
        return string.IsNullOrWhiteSpace(letters) ? flightNumber[..Math.Min(2, flightNumber.Length)].ToUpperInvariant() : letters.ToUpperInvariant();
    }

    private static string BuildReputationGrade(int score)
    {
        return score >= 85 ? "A" : score >= 70 ? "B" : score >= 40 ? "C" : "D";
    }

    private static string BuildAirlineBand(int score)
    {
        return score >= 85 ? "만족" : score >= 70 ? "보통" : score >= 55 ? "주의" : "불만";
    }

    private static int GetLandingFee(string sizeClass)
    {
        return string.Equals(sizeClass, "Wide", StringComparison.OrdinalIgnoreCase)
            ? 2_200_000
            : LandingFee;
    }

    private static int SeverityWeight(string severity)
    {
        return string.Equals(severity, "ERROR", StringComparison.OrdinalIgnoreCase) ? 2 : 1;
    }

    private static string? ReadString(JsonElement root, string name)
    {
        return root.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;
    }

    private static int ReadInt(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var property))
        {
            return 0;
        }

        return property.ValueKind switch
        {
            JsonValueKind.Number => property.GetInt32(),
            JsonValueKind.String when int.TryParse(property.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) => value,
            _ => 0,
        };
    }

    private static TimeSpan? ReadTime(JsonElement root, string name)
    {
        var value = ReadString(root, name);
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return TimeSpan.TryParseExact(value, new[] { @"hh\:mm\:ss", @"hh\:mm" }, CultureInfo.InvariantCulture, out var result)
            ? result
            : null;
    }

    private sealed record SatisfactionRecord(int Score, int DelayMinutes, int DelayPenalty, int OnboardWaitPenalty, int RemotePenalty);
}
