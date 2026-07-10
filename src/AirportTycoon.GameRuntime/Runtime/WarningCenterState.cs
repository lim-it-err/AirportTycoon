using AirportTycoon.Core.Logging;

namespace AirportTycoon.Game.Runtime;

public sealed class WarningCenterState
{
    private readonly Dictionary<string, WarningCenterEntry> _entries = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<WarningCenterEntry> Entries => _entries.Values
        .OrderByDescending(entry => entry.Time)
        .ThenByDescending(entry => entry.Sequence)
        .ToArray();

    public int Count => _entries.Count;

    public void Clear()
    {
        _entries.Clear();
    }

    public bool Apply(SimEventRecord record)
    {
        if (TryGetClearKey(record, out var clearKey))
        {
            return _entries.Remove(clearKey);
        }

        var entry = TryCreateEntry(record);
        if (entry is null)
        {
            return false;
        }

        _entries[entry.Key] = entry;
        return true;
    }

    private static WarningCenterEntry? TryCreateEntry(SimEventRecord record)
    {
        if (string.Equals(record.Type, "CurfewViolation", StringComparison.OrdinalIgnoreCase))
        {
            var flight = Field(record, "flight") ?? Field(record, "departureFlight") ?? "미상";
            var curfewTime = Field(record, "curfewTime") ?? "--:--";
            var actualDeparture = Field(record, "actualDeparture") ?? "--:--";
            return new WarningCenterEntry(
                $"curfew:{flight}",
                $"{flight} 커퓨 초과",
                $"{curfewTime} 커퓨 이후 {actualDeparture} 출발",
                flight,
                record.Time,
                record.Sequence);
        }

        if (!string.Equals(Field(record, "level"), "WARN", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (string.Equals(record.Type, "TurnAroundWarning", StringComparison.OrdinalIgnoreCase))
        {
            var departure = Field(record, "departureFlight") ?? Field(record, "flight") ?? "미상";
            var arrival = Field(record, "arrivalFlight");
            var readyAt = Field(record, "readyAt") ?? "--:--";
            var slot = Field(record, "slot") ?? "--:--";
            return new WarningCenterEntry(
                $"turnaround:{departure}",
                $"{departure} 준비 시간 부족",
                $"{readyAt} 준비 예상 · {slot} 슬롯보다 늦음" + (arrival is null ? string.Empty : $" · 도착 {arrival}"),
                departure,
                record.Time,
                record.Sequence);
        }

        if (string.Equals(record.Type, "StandOverlapForecast", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(record.Type, "StandOverlapMaterialized", StringComparison.OrdinalIgnoreCase))
        {
            var arrival = Field(record, "arrivalFlight") ?? Field(record, "flight") ?? "미상";
            var departure = Field(record, "departureFlight");
            var stand = Field(record, "stand") ?? Field(record, "standId") ?? "스탠드";
            return new WarningCenterEntry(
                $"stand-overlap:{arrival}",
                $"{arrival} {stand} 겹침",
                departure is null ? "스탠드가 비지 않아 대기 중" : $"{departure} 출발 지연으로 {stand} 점유 충돌",
                arrival,
                record.Time,
                record.Sequence);
        }

        if (string.Equals(record.Type, "GateHoldReminder", StringComparison.OrdinalIgnoreCase))
        {
            var flight = Field(record, "flight") ?? Field(record, "arrivalFlight") ?? "미상";
            var minutes = Field(record, "waitMinutes");
            return new WarningCenterEntry(
                $"gate-hold:{flight}",
                $"{flight} 게이트 대기",
                minutes is null ? "스탠드 배정을 기다리는 중" : $"게이트 대기 {minutes}분 경과",
                flight,
                record.Time,
                record.Sequence);
        }

        return null;
    }

    private static bool TryGetClearKey(SimEventRecord record, out string key)
    {
        if (string.Equals(record.Type, "TurnAroundWarningCleared", StringComparison.OrdinalIgnoreCase))
        {
            var departure = Field(record, "departureFlight") ?? Field(record, "flight");
            if (!string.IsNullOrWhiteSpace(departure))
            {
                key = $"turnaround:{departure}";
                return true;
            }
        }

        if (string.Equals(record.Type, "StandOverlapResolved", StringComparison.OrdinalIgnoreCase))
        {
            var arrival = Field(record, "arrivalFlight") ?? Field(record, "flight");
            if (!string.IsNullOrWhiteSpace(arrival))
            {
                key = $"stand-overlap:{arrival}";
                return true;
            }
        }

        if (string.Equals(record.Type, "StandAssigned", StringComparison.OrdinalIgnoreCase))
        {
            var arrival = Field(record, "arrivalFlight") ?? Field(record, "flight");
            if (!string.IsNullOrWhiteSpace(arrival))
            {
                key = $"gate-hold:{arrival}";
                return true;
            }
        }

        key = string.Empty;
        return false;
    }

    private static string? Field(SimEventRecord record, string name)
    {
        return record.Fields.FirstOrDefault(field => string.Equals(field.Name, name, StringComparison.OrdinalIgnoreCase))?.ToDisplayString();
    }
}
