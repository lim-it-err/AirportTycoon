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

        var aircraftTypes = LoadAircraftTypes(fullPath, dto);
        ValidateDto(dto, fullPath, aircraftTypes);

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
                rotation.LateInboundReason,
                rotation.LoadFactor ?? 0.85d,
                rotation.AircraftType,
                ResolveRecoveryProfile(rotation),
                rotation.HoldingBudgetMinutes ?? 35,
                rotation.RunwayId,
                rotation.ArrivalRunwayId,
                rotation.DepartureRunwayId)),
            dto.Stands.Select(stand => new StandDefinition(stand.StandId, ParseStandType(stand.Type))),
            aircraftTypes.Values,
            dto.BusFleet is null ? null : new BusFleetDefinition(dto.BusFleet.Count, dto.BusFleet.RoundTripMinutes),
            dto.RunwayCapacityProfiles.Select(profile => new RunwayCapacityProfile(
                ParseTime(profile.StartTime),
                ParseTime(profile.EndTime),
                profile.CapacityPerHour,
                profile.ForecastLeadMinutes,
                profile.Reason,
                profile.RunwayId)),
            dto.RunwayClosures.Select(closure => new RunwayClosureWindow(
                ParseTime(closure.StartTime),
                ParseTime(closure.EndTime),
                closure.Reason,
                closure.DiversionAfterMinutes,
                closure.RunwayId)),
            dto.GroundStops.Select(stop => new GroundStopWindow(
                ParseTime(stop.StartTime),
                ParseTime(stop.EndTime),
                stop.Origin,
                stop.DelayMinutes,
                stop.Reason)),
            dto.DiversionRequests.Select(request => new DiversionRequestDefinition(
                request.RequestId,
                ParseTime(request.RequestTime),
                request.Origin,
                request.AircraftType,
                request.PassengerCount,
                ParseTime(request.FuelDeadline),
                request.ArrivalFlightNumber,
                request.AircraftId)),
            ResolveCurfewTime(dto),
            ResolveRunways(dto));
    }

    private static void ValidateDto(ScenarioDto dto, string scenarioPath, IReadOnlyDictionary<string, AircraftTypeDefinition> aircraftTypes)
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

        var scenarioRunways = ResolveRunways(dto).ToArray();
        foreach (var runwayId in scenarioRunways)
        {
            if (!knownRunways.Contains(runwayId))
            {
                throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): 존재하지 않는 활주로 참조입니다: {runwayId}");
            }
        }

        var scenarioRunwaySet = new HashSet<string>(scenarioRunways, StringComparer.OrdinalIgnoreCase);

        var startTime = ParseTime(dto.StartTime);
        var endTime = ParseTime(dto.EndTime);
        var curfewTime = ResolveCurfewTime(dto);
        if (endTime <= startTime)
        {
            throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): endTime 이 startTime 보다 뒤여야 합니다.");
        }

        if (curfewTime.HasValue && curfewTime.Value < startTime)
        {
            throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): curfewTime 이 startTime 보다 빠를 수 없습니다.");
        }

        var seenRotationIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenFlightNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenStandIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var requiresAircraftType = dto.Stands.Count > 0 || dto.Rotations.Any(rotation => !string.IsNullOrWhiteSpace(rotation.AircraftType));

        foreach (var stand in dto.Stands)
        {
            if (!seenStandIds.Add(stand.StandId))
            {
                throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): 중복 standId 입니다: {stand.StandId}");
            }

            ParseStandType(stand.Type);
        }

        foreach (var rotation in dto.Rotations)
        {
            if (string.IsNullOrWhiteSpace(rotation.AircraftId))
            {
                throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): rotation {rotation.RotationId} 에 존재하지 않는 기체 참조가 있습니다.");
            }

            if (requiresAircraftType && string.IsNullOrWhiteSpace(rotation.AircraftType))
            {
                throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): rotation {rotation.RotationId} 에 aircraftType 이 필요합니다.");
            }

            if (!string.IsNullOrWhiteSpace(rotation.AircraftType) && !aircraftTypes.ContainsKey(rotation.AircraftType))
            {
                throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): 존재하지 않는 aircraftType 참조입니다: {rotation.AircraftType}");
            }

            if (rotation.LoadFactor.HasValue && (rotation.LoadFactor.Value < 0.0d || rotation.LoadFactor.Value > 1.0d))
            {
                throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): loadFactor 범위를 벗어났습니다: {rotation.RotationId}");
            }

            if (!string.IsNullOrWhiteSpace(rotation.RecoveryProfile))
            {
                ParseRecoveryProfile(rotation.RecoveryProfile);
            }

            if (rotation.HoldingBudgetMinutes.HasValue && rotation.HoldingBudgetMinutes.Value < 0)
            {
                throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): holdingBudgetMinutes 는 0 이상이어야 합니다: {rotation.RotationId}");
            }

            ValidateScenarioRunwayReference(scenarioPath, scenarioRunwaySet, rotation.RunwayId, $"rotation {rotation.RotationId}.runwayId");
            ValidateScenarioRunwayReference(scenarioPath, scenarioRunwaySet, rotation.ArrivalRunwayId, $"rotation {rotation.RotationId}.arrivalRunwayId");
            ValidateScenarioRunwayReference(scenarioPath, scenarioRunwaySet, rotation.DepartureRunwayId, $"rotation {rotation.RotationId}.departureRunwayId");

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

        if (dto.BusFleet is not null)
        {
            if (dto.BusFleet.Count < 1)
            {
                throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): busFleet.count 는 1 이상이어야 합니다.");
            }

            if (dto.BusFleet.RoundTripMinutes < 1)
            {
                throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): busFleet.roundTripMinutes 는 1 이상이어야 합니다.");
            }
        }

        foreach (var profile in dto.RunwayCapacityProfiles)
        {
            ValidateScenarioRunwayReference(scenarioPath, scenarioRunwaySet, profile.RunwayId, "runwayCapacityProfiles[].runwayId");
            _ = new RunwayCapacityProfile(ParseTime(profile.StartTime), ParseTime(profile.EndTime), profile.CapacityPerHour, profile.ForecastLeadMinutes, profile.Reason, profile.RunwayId);
        }

        foreach (var closure in dto.RunwayClosures)
        {
            ValidateScenarioRunwayReference(scenarioPath, scenarioRunwaySet, closure.RunwayId, "runwayClosures[].runwayId");
            _ = new RunwayClosureWindow(ParseTime(closure.StartTime), ParseTime(closure.EndTime), closure.Reason, closure.DiversionAfterMinutes, closure.RunwayId);
        }

        foreach (var stop in dto.GroundStops)
        {
            _ = new GroundStopWindow(ParseTime(stop.StartTime), ParseTime(stop.EndTime), stop.Origin, stop.DelayMinutes, stop.Reason);
        }

        var seenDiversionRequestIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var request in dto.DiversionRequests)
        {
            if (!seenDiversionRequestIds.Add(request.RequestId))
            {
                throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): 중복 diversion requestId 입니다: {request.RequestId}");
            }

            if (!aircraftTypes.ContainsKey(request.AircraftType))
            {
                throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): 존재하지 않는 diversion aircraftType 참조입니다: {request.AircraftType}");
            }

            if (!seenFlightNumbers.Add(request.ArrivalFlightNumber))
            {
                throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): 중복 다이버전 편명입니다: {request.ArrivalFlightNumber}");
            }

            _ = new DiversionRequestDefinition(
                request.RequestId,
                ParseTime(request.RequestTime),
                request.Origin,
                request.AircraftType,
                request.PassengerCount,
                ParseTime(request.FuelDeadline),
                request.ArrivalFlightNumber,
                request.AircraftId);
        }
    }

    private static Dictionary<string, AircraftTypeDefinition> LoadAircraftTypes(string scenarioPath, ScenarioDto dto)
    {
        if (dto.Stands.Count == 0 &&
            dto.Rotations.All(rotation => string.IsNullOrWhiteSpace(rotation.AircraftType)) &&
            dto.DiversionRequests.Count == 0)
        {
            return new Dictionary<string, AircraftTypeDefinition>(StringComparer.OrdinalIgnoreCase);
        }

        var aircraftTypesPath = ResolveAircraftTypesPath(scenarioPath);
        if (aircraftTypesPath is null)
        {
            throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): data/aircraft-types.json 을 찾지 못했습니다.");
        }

        var json = File.ReadAllText(aircraftTypesPath);
        var dtoRoot = JsonSerializer.Deserialize<AircraftTypesDto>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        }) ?? throw new InvalidOperationException($"기종 데이터 역직렬화에 실패했습니다: {aircraftTypesPath}");

        var definitions = new Dictionary<string, AircraftTypeDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var type in dtoRoot.Types)
        {
            if (definitions.ContainsKey(type.TypeId))
            {
                throw new InvalidOperationException($"기종 데이터 검증 실패({aircraftTypesPath}): 중복 typeId 입니다: {type.TypeId}");
            }

            definitions[type.TypeId] = new AircraftTypeDefinition(
                type.TypeId,
                ParseAircraftSizeClass(type.SizeClass),
                type.Seats,
                type.BaseTurnaroundMinutes);
        }

        return definitions;
    }

    private static string? ResolveAircraftTypesPath(string scenarioPath)
    {
        var current = new DirectoryInfo(Path.GetDirectoryName(scenarioPath) ?? Directory.GetCurrentDirectory());
        while (current is not null)
        {
            var directCandidate = Path.Combine(current.FullName, "aircraft-types.json");
            if (File.Exists(directCandidate))
            {
                return directCandidate;
            }

            var nestedCandidate = Path.Combine(current.FullName, "data", "aircraft-types.json");
            if (File.Exists(nestedCandidate))
            {
                return nestedCandidate;
            }

            current = current.Parent;
        }

        return null;
    }

    private static AircraftSizeClass ParseAircraftSizeClass(string value)
    {
        return value.Trim().ToLowerInvariant() switch
        {
            "narrow" => AircraftSizeClass.Narrow,
            "wide" => AircraftSizeClass.Wide,
            _ => throw new InvalidOperationException($"알 수 없는 sizeClass 입니다: {value}"),
        };
    }

    private static StandType ParseStandType(string value)
    {
        return value.Trim().ToLowerInvariant() switch
        {
            "contact-single" => StandType.ContactSingle,
            "contact-double" => StandType.ContactDouble,
            "remote" => StandType.Remote,
            _ => throw new InvalidOperationException($"알 수 없는 stand type 입니다: {value}"),
        };
    }

    private static RecoveryProfile ResolveRecoveryProfile(RotationDto rotation)
    {
        if (!string.IsNullOrWhiteSpace(rotation.RecoveryProfile))
        {
            return ParseRecoveryProfile(rotation.RecoveryProfile);
        }

        return IsLccFlight(rotation.ArrivalFlightNumber) || IsLccFlight(rotation.DepartureFlightNumber)
            ? RecoveryProfile.Aggressive
            : RecoveryProfile.None;
    }

    private static RecoveryProfile ParseRecoveryProfile(string value)
    {
        return value.Trim().ToLowerInvariant() switch
        {
            "none" => RecoveryProfile.None,
            "aggressive" => RecoveryProfile.Aggressive,
            _ => throw new InvalidOperationException($"알 수 없는 recoveryProfile 입니다: {value}"),
        };
    }

    private static bool IsLccFlight(string flightNumber)
    {
        return flightNumber.StartsWith("7C", StringComparison.OrdinalIgnoreCase) ||
               flightNumber.StartsWith("LJ", StringComparison.OrdinalIgnoreCase) ||
               flightNumber.StartsWith("TW", StringComparison.OrdinalIgnoreCase) ||
               flightNumber.StartsWith("BX", StringComparison.OrdinalIgnoreCase);
    }

    private static TimeSpan ParseTime(string value)
    {
        return TimeSpan.ParseExact(value, @"hh\:mm", null);
    }

    private static TimeSpan? ResolveCurfewTime(ScenarioDto dto)
    {
        if (!string.IsNullOrWhiteSpace(dto.CurfewTime))
        {
            return ParseTime(dto.CurfewTime);
        }

        return dto.ScenarioId.StartsWith("gmp-", StringComparison.OrdinalIgnoreCase)
            ? new TimeSpan(23, 0, 0)
            : null;
    }

    private static IReadOnlyList<string> ResolveRunways(ScenarioDto dto)
    {
        var runways = dto.Runways
            .Where(runwayId => !string.IsNullOrWhiteSpace(runwayId))
            .Select(runwayId => runwayId.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (runways.Length == 0)
        {
            return new[] { dto.RunwayId };
        }

        return runways.Contains(dto.RunwayId, StringComparer.OrdinalIgnoreCase)
            ? runways
            : new[] { dto.RunwayId }.Concat(runways).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static void ValidateScenarioRunwayReference(string scenarioPath, ISet<string> scenarioRunways, string? runwayId, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(runwayId))
        {
            return;
        }

        if (!scenarioRunways.Contains(runwayId))
        {
            throw new InvalidOperationException($"시나리오 검증 실패({scenarioPath}): {fieldName} 가 runways[]에 없는 활주로를 참조합니다: {runwayId}");
        }
    }

    private sealed class ScenarioDto
    {
        public string ScenarioId { get; set; } = string.Empty;

        public string RunwayId { get; set; } = string.Empty;

        public List<string> Runways { get; set; } = new();

        public string StartTime { get; set; } = string.Empty;

        public string EndTime { get; set; } = string.Empty;

        public string? CurfewTime { get; set; }

        public List<StandDto> Stands { get; set; } = new();

        public BusFleetDto? BusFleet { get; set; }

        public List<RotationDto> Rotations { get; set; } = new();

        public List<RunwayCapacityProfileDto> RunwayCapacityProfiles { get; set; } = new();

        public List<RunwayClosureDto> RunwayClosures { get; set; } = new();

        public List<GroundStopDto> GroundStops { get; set; } = new();

        public List<DiversionRequestDto> DiversionRequests { get; set; } = new();
    }

    private sealed class StandDto
    {
        public string StandId { get; set; } = string.Empty;

        public string Type { get; set; } = string.Empty;
    }

    private sealed class BusFleetDto
    {
        public int Count { get; set; }

        public int RoundTripMinutes { get; set; }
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

        public double? LoadFactor { get; set; }

        public string? AircraftType { get; set; }

        public string? RecoveryProfile { get; set; }

        public int? HoldingBudgetMinutes { get; set; }

        public string? RunwayId { get; set; }

        public string? ArrivalRunwayId { get; set; }

        public string? DepartureRunwayId { get; set; }
    }

    private sealed class RunwayCapacityProfileDto
    {
        public string StartTime { get; set; } = string.Empty;

        public string EndTime { get; set; } = string.Empty;

        public int CapacityPerHour { get; set; }

        public int ForecastLeadMinutes { get; set; } = 30;

        public string Reason { get; set; } = "Weather";

        public string? RunwayId { get; set; }
    }

    private sealed class RunwayClosureDto
    {
        public string StartTime { get; set; } = string.Empty;

        public string EndTime { get; set; } = string.Empty;

        public string Reason { get; set; } = "RunwayClosed";

        public int DiversionAfterMinutes { get; set; } = 45;

        public string? RunwayId { get; set; }
    }

    private sealed class GroundStopDto
    {
        public string StartTime { get; set; } = string.Empty;

        public string EndTime { get; set; } = string.Empty;

        public string Origin { get; set; } = string.Empty;

        public int DelayMinutes { get; set; }

        public string Reason { get; set; } = "CapacityExceeded";
    }

    private sealed class DiversionRequestDto
    {
        public string RequestId { get; set; } = string.Empty;

        public string RequestTime { get; set; } = string.Empty;

        public string Origin { get; set; } = string.Empty;

        public string AircraftType { get; set; } = string.Empty;

        public int PassengerCount { get; set; }

        public string FuelDeadline { get; set; } = string.Empty;

        public string ArrivalFlightNumber { get; set; } = string.Empty;

        public string AircraftId { get; set; } = string.Empty;
    }

    private sealed class AircraftTypesDto
    {
        public List<AircraftTypeDto> Types { get; set; } = new();
    }

    private sealed class AircraftTypeDto
    {
        public string TypeId { get; set; } = string.Empty;

        public string SizeClass { get; set; } = string.Empty;

        public int Seats { get; set; }

        public int BaseTurnaroundMinutes { get; set; }
    }
}
