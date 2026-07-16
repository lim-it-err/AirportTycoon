namespace AirportTycoon.Core.Simulation;

public sealed class FlightRotationPlan
{
    public FlightRotationPlan(
        string rotationId,
        string aircraftId,
        string arrivalFlightNumber,
        string departureFlightNumber,
        TimeSpan arrivalSlotTime,
        TimeSpan? departureSlotTime,
        int minimumTurnaroundMinutes,
        int plannedArrivalDelayMinutes = 0,
        int randomArrivalDelayMaxMinutes = 0,
        TimeSpan? lateInboundTriggerTime = null,
        int lateInboundDelayMinutes = 0,
        string? lateInboundReason = null,
        double loadFactor = 0.85d,
        string? aircraftTypeId = null,
        RecoveryProfile recoveryProfile = RecoveryProfile.None,
        int holdingBudgetMinutes = 35,
        string? runwayId = null,
        string? arrivalRunwayId = null,
        string? departureRunwayId = null)
    {
        if (string.IsNullOrWhiteSpace(rotationId))
        {
            throw new ArgumentException("회전 ID는 비어 있을 수 없습니다.", nameof(rotationId));
        }

        if (string.IsNullOrWhiteSpace(aircraftId))
        {
            throw new ArgumentException("기체 ID는 비어 있을 수 없습니다.", nameof(aircraftId));
        }

        if (string.IsNullOrWhiteSpace(arrivalFlightNumber))
        {
            throw new ArgumentException("도착편 번호는 비어 있을 수 없습니다.", nameof(arrivalFlightNumber));
        }

        if (string.IsNullOrWhiteSpace(departureFlightNumber))
        {
            throw new ArgumentException("출발편 번호는 비어 있을 수 없습니다.", nameof(departureFlightNumber));
        }

        if (minimumTurnaroundMinutes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(minimumTurnaroundMinutes), "턴어라운드 시간은 1분 이상이어야 합니다.");
        }

        if (plannedArrivalDelayMinutes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(plannedArrivalDelayMinutes), "도착 지연은 0 이상이어야 합니다.");
        }

        if (randomArrivalDelayMaxMinutes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(randomArrivalDelayMaxMinutes), "랜덤 지연 최대치는 0 이상이어야 합니다.");
        }

        if (lateInboundDelayMinutes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(lateInboundDelayMinutes), "late inbound 지연 분은 0 이상이어야 합니다.");
        }

        if (loadFactor is < 0.0d or > 1.0d)
        {
            throw new ArgumentOutOfRangeException(nameof(loadFactor), "탑승률은 0.0 이상 1.0 이하여야 합니다.");
        }

        if (holdingBudgetMinutes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(holdingBudgetMinutes), "공중 대기 연료 여유는 0 이상이어야 합니다.");
        }

        RotationId = rotationId;
        AircraftId = aircraftId;
        ArrivalFlightNumber = arrivalFlightNumber;
        DepartureFlightNumber = departureFlightNumber;
        ArrivalSlotTime = arrivalSlotTime;
        DepartureSlotTime = departureSlotTime;
        MinimumTurnaroundMinutes = minimumTurnaroundMinutes;
        PlannedArrivalDelayMinutes = plannedArrivalDelayMinutes;
        RandomArrivalDelayMaxMinutes = randomArrivalDelayMaxMinutes;
        LateInboundTriggerTime = lateInboundTriggerTime;
        LateInboundDelayMinutes = lateInboundDelayMinutes;
        LateInboundReason = string.IsNullOrWhiteSpace(lateInboundReason) ? "LateInbound" : lateInboundReason;
        LoadFactor = loadFactor;
        AircraftTypeId = string.IsNullOrWhiteSpace(aircraftTypeId) ? null : aircraftTypeId;
        RecoveryProfile = recoveryProfile;
        HoldingBudgetMinutes = holdingBudgetMinutes;
        RunwayId = string.IsNullOrWhiteSpace(runwayId) ? null : runwayId.Trim();
        ArrivalRunwayId = string.IsNullOrWhiteSpace(arrivalRunwayId) ? RunwayId : arrivalRunwayId.Trim();
        DepartureRunwayId = string.IsNullOrWhiteSpace(departureRunwayId) ? RunwayId : departureRunwayId.Trim();
    }

    public string RotationId { get; }

    public string AircraftId { get; }

    public string ArrivalFlightNumber { get; }

    public string DepartureFlightNumber { get; }

    public TimeSpan ArrivalSlotTime { get; }

    public TimeSpan? DepartureSlotTime { get; }

    public int MinimumTurnaroundMinutes { get; }

    public int PlannedArrivalDelayMinutes { get; }

    public int RandomArrivalDelayMaxMinutes { get; }

    public TimeSpan? LateInboundTriggerTime { get; }

    public int LateInboundDelayMinutes { get; }

    public string LateInboundReason { get; }

    public double LoadFactor { get; }

    public string? AircraftTypeId { get; }

    public RecoveryProfile RecoveryProfile { get; }

    public int HoldingBudgetMinutes { get; }

    public string? RunwayId { get; }

    public string? ArrivalRunwayId { get; }

    public string? DepartureRunwayId { get; }
}
