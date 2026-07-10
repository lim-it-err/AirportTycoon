using AirportTycoon.Core.Simulation;

namespace AirportTycoon.Game.Runtime;

public static class CampaignShellCatalog
{
    private static readonly CampaignAirportCard[] Cards =
    {
        new(
            "GMP",
            "김포 (GMP)",
            "입문",
            "약 100편/일",
            "23:00 커퓨 · 짧은 국내선 턴어라운드",
            "평판 B+",
            "최고 OTP --",
            IsLocked: false,
            UnlockCondition: string.Empty,
            ScenarioFileName: "gmp-day1.json"),
        new(
            "CJU",
            "제주 (CJU)",
            "중급",
            "약 200편/일",
            "단일 활주로 · 파도형 러시",
            "평판 B",
            "최고 OTP --",
            IsLocked: false,
            UnlockCondition: string.Empty,
            ScenarioFileName: "cju-day1.json"),
        new(
            "ICN",
            "인천 (ICN)",
            "고급",
            "약 330편/일",
            "24시간 허브 · 다이버전 대응",
            "평판 잠김",
            "최고 기록 잠김",
            IsLocked: true,
            UnlockCondition: "해금 조건: CJU 평판 A 달성",
            ScenarioFileName: "icn-day1.json"),
    };

    public static IReadOnlyList<CampaignAirportCard> CreateAirportCards() => Cards;

    public static IReadOnlyList<CampaignAirportCard> CreateAirportCards(CampaignSaveData? save)
    {
        if (save is null)
        {
            return CreateAirportCards();
        }

        return Cards.Select(card => ApplySave(card, save)).ToArray();
    }

    public static CampaignAirportCard GetAirportCard(string airportId)
    {
        var card = Cards.FirstOrDefault(item => string.Equals(item.AirportId, airportId, StringComparison.OrdinalIgnoreCase));
        return card ?? Cards[0];
    }

    public static CampaignDayBriefing BuildDayBriefing(
        string airportId,
        int dayNumber,
        string reputationSummary,
        int arrivalCount,
        int departureCount,
        IEnumerable<CampaignPeakWindow> peakWindows,
        IEnumerable<string> specialForecasts)
    {
        var card = GetAirportCard(airportId);
        var peakSummary = FormatPeakSummary(peakWindows);
        var specialForecast = specialForecasts
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Select(item => item.Trim())
            .FirstOrDefault();

        return new CampaignDayBriefing(
            card.AirportId,
            card.Name,
            Math.Max(1, dayNumber),
            string.IsNullOrWhiteSpace(reputationSummary) ? card.ReputationSummary : reputationSummary,
            Math.Max(0, arrivalCount),
            Math.Max(0, departureCount),
            peakSummary,
            specialForecast,
            card.ScenarioFileName);
    }

    public static IEnumerable<string> BuildSpecialForecasts(AirportScenario scenario)
    {
        var forecasts = new List<(TimeSpan StartTime, string Text)>();
        forecasts.AddRange(scenario.RunwayClosures.Select(item => (
            item.StartTime,
            $"{item.StartTime:hh\\:mm}-{item.EndTime:hh\\:mm} 활주로 폐쇄 위험 ({item.Reason})")));
        forecasts.AddRange(scenario.RunwayCapacityProfiles.Select(item => (
            item.StartTime,
            $"{item.StartTime:hh\\:mm}-{item.EndTime:hh\\:mm} 활주로 용량 {item.CapacityPerHour}/h ({item.Reason})")));
        forecasts.AddRange(scenario.GroundStops.Select(item => (
            item.StartTime,
            $"{item.StartTime:hh\\:mm}-{item.EndTime:hh\\:mm} {item.Origin} 그라운드 스톱 +{item.DelayMinutes}분 ({item.Reason})")));
        forecasts.AddRange(scenario.Rotations
            .Where(item => item.LateInboundTriggerTime.HasValue && item.LateInboundDelayMinutes > 0)
            .Select(item => (
                item.LateInboundTriggerTime!.Value,
                $"{item.LateInboundTriggerTime.Value:hh\\:mm} {item.ArrivalFlightNumber} 지연 예고 +{item.LateInboundDelayMinutes}분 ({item.LateInboundReason})")));
        forecasts.AddRange(scenario.DiversionRequests.Select(item => (
            item.RequestTime,
            $"{item.RequestTime:hh\\:mm} {item.Origin} 다이버전 요청 예상 {item.ArrivalFlightNumber} ({item.AircraftTypeId})")));

        return forecasts
            .OrderBy(item => item.StartTime)
            .Select(item => item.Text)
            .Take(1)
            .ToArray();
    }

    private static string FormatPeakSummary(IEnumerable<CampaignPeakWindow> peakWindows)
    {
        var windows = peakWindows
            .Where(item => item.OperationCount > 0)
            .OrderByDescending(item => item.OperationCount)
            .ThenBy(item => item.StartTime)
            .Take(2)
            .Select(item => $"{item.StartTime:hh\\:mm}-{item.EndTime:hh\\:mm} {item.OperationCount}회")
            .ToArray();

        return windows.Length == 0 ? "피크 없음" : string.Join(", ", windows);
    }

    private static CampaignAirportCard ApplySave(CampaignAirportCard card, CampaignSaveData save)
    {
        var isIcnUnlocked = string.Equals(card.AirportId, "ICN", StringComparison.OrdinalIgnoreCase) && save.UnlocksIcn();
        var hasAirportProgress = save.AirportReputations.TryGetValue(card.AirportId, out var progress);
        var reputationSummary = hasAirportProgress
            ? $"평판 {progress!.ReputationGrade} ({progress.ReputationScore})"
            : card.ReputationSummary;

        return card with
        {
            IsLocked = card.IsLocked && !isIcnUnlocked,
            UnlockCondition = isIcnUnlocked ? string.Empty : card.UnlockCondition,
            ReputationSummary = reputationSummary,
        };
    }
}
