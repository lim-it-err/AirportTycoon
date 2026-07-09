namespace AirportTycoon.Game.Runtime;

public static class ScenarioDescriptionCatalog
{
    private static readonly Dictionary<string, string> Descriptions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["gmp-fog"] = "안개 아침: 08:30까지 감편 운항과 출발 적체를 버텨라",
        ["cju-typhoon"] = "태풍 접근: 오후 용량 축소와 다이버전 요청이 한꺼번에 몰린다",
        ["gmp-blizzard"] = "폭설: 11~13시 활주로 폐쇄 후 복구 큐로 커퓨를 피하라",
    };

    public static string? GetDescription(string scenarioId)
    {
        return Descriptions.TryGetValue(scenarioId, out var description) ? description : null;
    }

    public static string FormatSelectorLabel(string scenarioId)
    {
        var description = GetDescription(scenarioId);
        return string.IsNullOrWhiteSpace(description)
            ? scenarioId
            : $"{scenarioId} — {description}";
    }
}
