using System.Text.Json;
using AirportTycoon.Core.Simulation;

namespace AirportTycoon.Core.Replay;

public static class ReplayScenarioLoader
{
    public static AirportScenario Load(string scenarioPath)
    {
        var fullPath = Path.GetFullPath(scenarioPath);
        var json = File.ReadAllText(fullPath);
        var dto = JsonSerializer.Deserialize<ScenarioDto>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        }) ?? throw new InvalidOperationException("시나리오 JSON 역직렬화에 실패했습니다.");

        ValidateDto(dto, fullPath);

        return new AirportScenario(
            dto.ScenarioId,
            dto.RunwayId,
            ParseTime(dto.StartTime),
            ParseTime(dto.EndTime),
            dto.Rotations.Select(rotation => new FlightRotationPlan(
                rotation.RotationId,
                rotation.AircraftId,
                rotation.ArrivalFlightNumber,
                rotation.DepartureFlightNumber,
                ParseTime(rotation.ArrivalSlotTime),
                string.IsNullOrWhiteSpace(rotation.DepartureSlotTime) ? null : ParseTime(rotation.DepartureSlotTime),
                rotation.MinimumTurnaroundMinutes,
                rotation.PlannedArrivalDelayMinutes,
                rotation.RandomArrivalDelayMaxMinutes,
                string.IsNullOrWhiteSpace(rotation.LateInboundTriggerTime) ? null : ParseTime(rotation.LateInboundTriggerTime),
                rotation.LateInboundDelayMinutes,
                rotation.LateInboundReason)));
    }

    private static void ValidateDto(ScenarioDto dto, string scenarioPath)
    {
        if (string.IsNullOrWhiteSpace(dto.RunwayId))
        {
            throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): 활주로 참조가 비어 있습니다.");
        }

        var knownRunways = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "RWY07",
            "RWY14L",
            "RWY14R",
            "RWY32L",
            "RWY32R",
        };

        if (!knownRunways.Contains(dto.RunwayId))
        {
            throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): 존재하지 않는 활주로 참조입니다: {dto.RunwayId}");
        }

        var startTime = ParseTime(dto.StartTime);
        var endTime = ParseTime(dto.EndTime);
        if (endTime <= startTime)
        {
            throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): endTime 이 startTime 보다 뒤여야 합니다.");
        }

        var seenRotationIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenFlightNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rotation in dto.Rotations)
        {
            if (string.IsNullOrWhiteSpace(rotation.AircraftId))
            {
                throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): rotation {rotation.RotationId} 에 존재하지 않는 기체 참조가 있습니다.");
            }

            if (!seenRotationIds.Add(rotation.RotationId))
            {
                throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): 중복 rotationId 입니다: {rotation.RotationId}");
            }

            if (!seenFlightNumbers.Add(rotation.ArrivalFlightNumber) || !seenFlightNumbers.Add(rotation.DepartureFlightNumber))
            {
                throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): 중복 편명이 있습니다: {rotation.ArrivalFlightNumber}/{rotation.DepartureFlightNumber}");
            }

            var arrivalTime = ParseTime(rotation.ArrivalSlotTime);
            if (arrivalTime < startTime || arrivalTime > endTime)
            {
                throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): arrivalSlotTime 이 시나리오 범위를 벗어났습니다: {rotation.ArrivalFlightNumber}");
            }

            if (!string.IsNullOrWhiteSpace(rotation.DepartureSlotTime))
            {
                var departureTime = ParseTime(rotation.DepartureSlotTime);
                if (departureTime < arrivalTime)
                {
                    throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): 시간 역전(도착 후 출발 이전)이 있습니다: {rotation.DepartureFlightNumber}");
                }

                if (departureTime > endTime)
                {
                    throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): departureSlotTime 이 시나리오 종료 시각을 넘습니다: {rotation.DepartureFlightNumber}");
                }
            }
        }
    }

    private static TimeSpan ParseTime(string value)
    {
        return TimeSpan.ParseExact(value, @"hh\:mm", null);
    }

    private sealed class ScenarioDto
    {
        public string ScenarioId { get; set; } = string.Empty;

        public string RunwayId { get; set; } = string.Empty;

        public string StartTime { get; set; } = string.Empty;

        public string EndTime { get; set; } = string.Empty;

        public List<RotationDto> Rotations { get; set; } = new();
    }

    private sealed class RotationDto
    {
        public string RotationId { get; set; } = string.Empty;

        public string AircraftId { get; set; } = string.Empty;

        public string ArrivalFlightNumber { get; set; } = string.Empty;

        public string DepartureFlightNumber { get; set; } = string.Empty;

        public string ArrivalSlotTime { get; set; } = string.Empty;

        public string? DepartureSlotTime { get; set; }

        public int MinimumTurnaroundMinutes { get; set; }

        public int PlannedArrivalDelayMinutes { get; set; }

        public int RandomArrivalDelayMaxMinutes { get; set; }

        public string? LateInboundTriggerTime { get; set; }

        public int LateInboundDelayMinutes { get; set; }

        public string? LateInboundReason { get; set; }
    }
}
