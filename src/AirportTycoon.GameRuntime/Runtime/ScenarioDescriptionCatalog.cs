namespace AirportTycoon.Game.Runtime;

public static class ScenarioDescriptionCatalog
{
    private static readonly Dictionary<string, string> Descriptions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["gmp-fog"] = "안개 아침: 08:30까지 감편 운항과 출발 적체를 버텨라",
        ["cju-typhoon"] = "태풍 접근: 오후 용량 축소와 다이버전 요청이 한꺼번에 몰린다",
        ["gmp-blizzard"] = "폭설: 11~13시 활주로 폐쇄 후 복구 큐로 커퓨를 피하라",
        ["gmp-chuseok"] = "추석 만석 러시: 쌍봉 포화와 23시 커퓨 쇼다운",
        ["gmp-aog"] = "AOG 도미노: 고장 기체 2대의 지연 연쇄를 끊어라",
        ["gmp-summit"] = "국빈 방문: 예고 폐쇄 3창을 미리 비워내는 퍼즐",
        ["gmp-bus-strike"] = "버스 파업: 버스 1대로 리모트 지옥을 버텨라",
        ["gmp-suneung"] = "수능일: 듣기평가 폐쇄 3연타 사이 틈새 슬롯 싸움",
        ["gmp-redeye-inbound"] = "커퓨 전쟁: 저녁 국제선 지연 유입과 연료 칼끝",
        ["cju-fieldtrip"] = "수학여행 제주: 만석 단체 러시와 버스 병목",
        ["gmp-calm-bonus"] = "평온한 보너스 날: 다이버전 기회를 받을지 흘릴지 선택",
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
