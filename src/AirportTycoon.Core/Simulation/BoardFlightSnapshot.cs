namespace AirportTycoon.Core.Simulation;

public sealed class BoardFlightSnapshot
{
    public BoardFlightSnapshot(
        string rotationId,
        string aircraftId,
        string flightNumber,
        string linkedFlightNumber,
        string runwayId,
        RunwayOperationType operationType,
        TimeSpan slotTime,
        FlightPhase phase,
        BoardFlightVisualStatus visualStatus,
        int delayMinutes,
        bool isLocked,
        string statusText,
        string? waitingReason,
        int? expectedWaitMinutes,
        int passengerCount,
        PassengerPhase? passengerPhase,
        string? currentStandId,
        StandType? currentStandType,
        int onboardWaitMinutes,
        int satisfactionScore,
        int delayPenalty,
        int onboardWaitPenalty,
        int remotePenalty,
        InboundFlightStatus inboundStatus = InboundFlightStatus.None,
        string? inboundStatusText = null,
        TimeSpan? inboundEta = null)
    {
        RotationId = rotationId ?? throw new ArgumentNullException(nameof(rotationId));
        AircraftId = aircraftId ?? throw new ArgumentNullException(nameof(aircraftId));
        FlightNumber = flightNumber ?? throw new ArgumentNullException(nameof(flightNumber));
        LinkedFlightNumber = linkedFlightNumber ?? throw new ArgumentNullException(nameof(linkedFlightNumber));
        RunwayId = runwayId ?? throw new ArgumentNullException(nameof(runwayId));
        OperationType = operationType;
        SlotTime = slotTime;
        Phase = phase;
        VisualStatus = visualStatus;
        DelayMinutes = delayMinutes;
        IsLocked = isLocked;
        StatusText = statusText ?? throw new ArgumentNullException(nameof(statusText));
        WaitingReason = waitingReason;
        ExpectedWaitMinutes = expectedWaitMinutes;
        PassengerCount = passengerCount;
        PassengerPhase = passengerPhase;
        CurrentStandId = currentStandId;
        CurrentStandType = currentStandType;
        OnboardWaitMinutes = onboardWaitMinutes;
        SatisfactionScore = satisfactionScore;
        DelayPenalty = delayPenalty;
        OnboardWaitPenalty = onboardWaitPenalty;
        RemotePenalty = remotePenalty;
        InboundStatus = inboundStatus;
        InboundStatusText = inboundStatusText;
        InboundEta = inboundEta;
    }

    public string RotationId { get; }

    public string AircraftId { get; }

    public string FlightNumber { get; }

    public string LinkedFlightNumber { get; }

    public string RunwayId { get; }

    public RunwayOperationType OperationType { get; }

    public TimeSpan SlotTime { get; }

    public FlightPhase Phase { get; }

    public BoardFlightVisualStatus VisualStatus { get; }

    public int DelayMinutes { get; }

    public bool IsLocked { get; }

    public string StatusText { get; }

    public string? WaitingReason { get; }

    public int? ExpectedWaitMinutes { get; }

    public int PassengerCount { get; }

    public PassengerPhase? PassengerPhase { get; }

    public string? CurrentStandId { get; }

    public StandType? CurrentStandType { get; }

    public int OnboardWaitMinutes { get; }

    public int SatisfactionScore { get; }

    public int DelayPenalty { get; }

    public int OnboardWaitPenalty { get; }

    public int RemotePenalty { get; }

    public InboundFlightStatus InboundStatus { get; }

    public string? InboundStatusText { get; }

    public TimeSpan? InboundEta { get; }
}
