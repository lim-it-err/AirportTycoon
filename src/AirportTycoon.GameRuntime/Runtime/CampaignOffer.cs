namespace AirportTycoon.Game.Runtime;

public sealed record CampaignOffer(
    string OfferId,
    string AirlineCode,
    string AirlineName,
    int RoundTripsPerDay,
    TimeSpan PreferredArrivalTime,
    int DurationDays,
    bool RemoteStandAllowed,
    int RevenueBonusPerDeparture)
{
    public string ConstraintSummary => RemoteStandAllowed ? "리모트 허용" : "리모트 불가";

    public string BuildCardText()
    {
        return $"{AirlineName} {RoundTripsPerDay}왕복/일 · 희망 {PreferredArrivalTime:hh\\:mm}대 · {DurationDays}일 · {ConstraintSummary}";
    }

    public CampaignContractSaveData Accept(int timeOffsetMinutes)
    {
        return new CampaignContractSaveData(
            ContractId: $"CON-{OfferId}",
            AirlineCode,
            DisplayName: $"{AirlineName} {RoundTripsPerDay}왕복 계약")
        {
            OfferId = OfferId,
            RoundTripsPerDay = RoundTripsPerDay,
            PreferredArrivalTime = PreferredArrivalTime.ToString(@"hh\:mm"),
            DurationDays = DurationDays,
            RemainingDays = DurationDays,
            TimeOffsetMinutes = Math.Clamp(timeOffsetMinutes, -30, 30),
            RemoteStandAllowed = RemoteStandAllowed,
            RevenueBonusPerDeparture = RevenueBonusPerDeparture,
        };
    }
}
