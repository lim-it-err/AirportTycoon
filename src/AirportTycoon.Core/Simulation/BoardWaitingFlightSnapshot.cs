namespace AirportTycoon.Core.Simulation;

public sealed class BoardWaitingFlightSnapshot
{
    public BoardWaitingFlightSnapshot(
        string rotationId,
        string arrivalFlightNumber,
        string departureFlightNumber,
        string aircraftId,
        string waitingReason,
        int passengerCount,
        int onboardWaitMinutes)
    {
        RotationId = rotationId ?? throw new ArgumentNullException(nameof(rotationId));
        ArrivalFlightNumber = arrivalFlightNumber ?? throw new ArgumentNullException(nameof(arrivalFlightNumber));
        DepartureFlightNumber = departureFlightNumber ?? throw new ArgumentNullException(nameof(departureFlightNumber));
        AircraftId = aircraftId ?? throw new ArgumentNullException(nameof(aircraftId));
        WaitingReason = waitingReason ?? throw new ArgumentNullException(nameof(waitingReason));
        PassengerCount = passengerCount;
        OnboardWaitMinutes = onboardWaitMinutes;
    }

    public string RotationId { get; }

    public string ArrivalFlightNumber { get; }

    public string DepartureFlightNumber { get; }

    public string AircraftId { get; }

    public string WaitingReason { get; }

    public int PassengerCount { get; }

    public int OnboardWaitMinutes { get; }
}
