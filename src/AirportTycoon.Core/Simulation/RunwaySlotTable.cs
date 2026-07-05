using AirportTycoon.Core.Abstractions;
using AirportTycoon.Core.Logging;

namespace AirportTycoon.Core.Simulation;

public sealed class RunwaySlotTable
{
    private static readonly TimeSpan SlotSize = TimeSpan.FromMinutes(5);

    private readonly string _runwayId;
    private readonly Dictionary<TimeSpan, RunwaySlotAssignment> _assignmentsByTime = new();
    private readonly Dictionary<string, RunwaySlotAssignment> _assignmentsByFlight = new(StringComparer.OrdinalIgnoreCase);
    private readonly ISimEventSink _eventSink;

    public RunwaySlotTable(string runwayId, ISimEventSink eventSink)
    {
        if (string.IsNullOrWhiteSpace(runwayId))
        {
            throw new ArgumentException("활주로 ID는 비어 있을 수 없습니다.", nameof(runwayId));
        }

        _runwayId = runwayId;
        _eventSink = eventSink ?? throw new ArgumentNullException(nameof(eventSink));
    }

    public bool TryAssign(string flightNumber, TimeSpan slotTime, RunwayOperationType operationType, TimeSpan eventTime, out string? rejectionReason)
    {
        EnsureSlotAligned(slotTime);

        if (_assignmentsByTime.TryGetValue(slotTime, out var existingAssignment))
        {
            rejectionReason = $"이미 {existingAssignment.FlightNumber} 편이 슬롯을 점유 중입니다.";
            EmitSlotAssignmentRejected(eventTime, flightNumber, slotTime, rejectionReason);
            return false;
        }

        var assignment = new RunwaySlotAssignment(_runwayId, flightNumber, slotTime, operationType);
        _assignmentsByTime.Add(slotTime, assignment);
        _assignmentsByFlight[flightNumber] = assignment;
        rejectionReason = null;
        return true;
    }

    public bool TryReassign(string flightNumber, TimeSpan newSlotTime, TimeSpan eventTime, out string? rejectionReason)
    {
        EnsureSlotAligned(newSlotTime);

        if (!CanReassign(flightNumber, newSlotTime, out rejectionReason))
        {
            EmitSlotAssignmentRejected(eventTime, flightNumber, newSlotTime, rejectionReason!);
            return false;
        }

        var existingAssignment = _assignmentsByFlight[flightNumber];
        _assignmentsByTime.Remove(existingAssignment.SlotTime);
        var replacement = new RunwaySlotAssignment(_runwayId, flightNumber, newSlotTime, existingAssignment.OperationType);
        _assignmentsByTime[newSlotTime] = replacement;
        _assignmentsByFlight[flightNumber] = replacement;
        rejectionReason = null;
        return true;
    }

    public bool TryReassignPair(
        string firstFlightNumber,
        TimeSpan firstNewSlotTime,
        string secondFlightNumber,
        TimeSpan secondNewSlotTime,
        TimeSpan eventTime,
        out string? rejectionReason)
    {
        EnsureSlotAligned(firstNewSlotTime);
        EnsureSlotAligned(secondNewSlotTime);

        if (!CanReassignPair(firstFlightNumber, firstNewSlotTime, secondFlightNumber, secondNewSlotTime, out rejectionReason))
        {
            EmitSlotAssignmentRejected(eventTime, firstFlightNumber, firstNewSlotTime, rejectionReason!);
            return false;
        }

        var firstExisting = _assignmentsByFlight[firstFlightNumber];
        var secondExisting = _assignmentsByFlight[secondFlightNumber];
        _assignmentsByTime.Remove(firstExisting.SlotTime);
        _assignmentsByTime.Remove(secondExisting.SlotTime);

        var firstReplacement = new RunwaySlotAssignment(_runwayId, firstFlightNumber, firstNewSlotTime, firstExisting.OperationType);
        var secondReplacement = new RunwaySlotAssignment(_runwayId, secondFlightNumber, secondNewSlotTime, secondExisting.OperationType);
        _assignmentsByTime[firstNewSlotTime] = firstReplacement;
        _assignmentsByTime[secondNewSlotTime] = secondReplacement;
        _assignmentsByFlight[firstFlightNumber] = firstReplacement;
        _assignmentsByFlight[secondFlightNumber] = secondReplacement;
        rejectionReason = null;
        return true;
    }

    public bool TryReassignMany(IReadOnlyDictionary<string, TimeSpan> newSlotTimesByFlight, TimeSpan eventTime, out string? rejectionReason)
    {
        if (newSlotTimesByFlight.Count == 0)
        {
            rejectionReason = null;
            return true;
        }

        foreach (var item in newSlotTimesByFlight)
        {
            EnsureSlotAligned(item.Value);
            if (!_assignmentsByFlight.ContainsKey(item.Key))
            {
                rejectionReason = "기존 슬롯 배정이 없습니다.";
                EmitSlotAssignmentRejected(eventTime, item.Key, item.Value, rejectionReason);
                return false;
            }
        }

        var duplicateSlot = newSlotTimesByFlight
            .GroupBy(item => item.Value)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicateSlot is not null)
        {
            rejectionReason = $"여러 편이 같은 슬롯 {duplicateSlot.Key:hh\\:mm} 으로 이동하려 합니다.";
            EmitSlotAssignmentRejected(eventTime, duplicateSlot.First().Key, duplicateSlot.Key, rejectionReason);
            return false;
        }

        foreach (var item in newSlotTimesByFlight)
        {
            if (_assignmentsByTime.TryGetValue(item.Value, out var occupyingAssignment) &&
                !newSlotTimesByFlight.ContainsKey(occupyingAssignment.FlightNumber) &&
                !string.Equals(occupyingAssignment.FlightNumber, item.Key, StringComparison.OrdinalIgnoreCase))
            {
                rejectionReason = $"이미 {occupyingAssignment.FlightNumber} 편이 새 슬롯을 점유 중입니다.";
                EmitSlotAssignmentRejected(eventTime, item.Key, item.Value, rejectionReason);
                return false;
            }
        }

        var replacements = new List<RunwaySlotAssignment>(newSlotTimesByFlight.Count);
        foreach (var item in newSlotTimesByFlight)
        {
            var existingAssignment = _assignmentsByFlight[item.Key];
            replacements.Add(new RunwaySlotAssignment(_runwayId, item.Key, item.Value, existingAssignment.OperationType));
        }

        foreach (var item in newSlotTimesByFlight)
        {
            var existingAssignment = _assignmentsByFlight[item.Key];
            _assignmentsByTime.Remove(existingAssignment.SlotTime);
        }

        foreach (var replacement in replacements)
        {
            _assignmentsByTime[replacement.SlotTime] = replacement;
            _assignmentsByFlight[replacement.FlightNumber] = replacement;
        }

        rejectionReason = null;
        return true;
    }

    public bool CanReassign(string flightNumber, TimeSpan newSlotTime, out string? rejectionReason)
    {
        EnsureSlotAligned(newSlotTime);

        if (!_assignmentsByFlight.TryGetValue(flightNumber, out _))
        {
            rejectionReason = "기존 슬롯 배정이 없습니다.";
            return false;
        }

        if (_assignmentsByTime.TryGetValue(newSlotTime, out var occupyingAssignment) &&
            !string.Equals(occupyingAssignment.FlightNumber, flightNumber, StringComparison.OrdinalIgnoreCase))
        {
            rejectionReason = $"이미 {occupyingAssignment.FlightNumber} 편이 새 슬롯을 점유 중입니다.";
            return false;
        }

        rejectionReason = null;
        return true;
    }

    public bool CanReassignPair(
        string firstFlightNumber,
        TimeSpan firstNewSlotTime,
        string secondFlightNumber,
        TimeSpan secondNewSlotTime,
        out string? rejectionReason)
    {
        EnsureSlotAligned(firstNewSlotTime);
        EnsureSlotAligned(secondNewSlotTime);

        if (firstNewSlotTime == secondNewSlotTime)
        {
            rejectionReason = "도착/출발 슬롯 목적지가 같습니다.";
            return false;
        }

        if (!_assignmentsByFlight.ContainsKey(firstFlightNumber) || !_assignmentsByFlight.ContainsKey(secondFlightNumber))
        {
            rejectionReason = "기존 슬롯 배정이 없습니다.";
            return false;
        }

        if (IsOccupiedByOther(firstNewSlotTime, firstFlightNumber, secondFlightNumber, out var firstOccupier))
        {
            rejectionReason = $"이미 {firstOccupier} 편이 도착 슬롯 목적지를 점유 중입니다.";
            return false;
        }

        if (IsOccupiedByOther(secondNewSlotTime, firstFlightNumber, secondFlightNumber, out var secondOccupier))
        {
            rejectionReason = $"이미 {secondOccupier} 편이 출발 슬롯 목적지를 점유 중입니다.";
            return false;
        }

        rejectionReason = null;
        return true;
    }

    public TimeSpan? GetAssignedSlot(string flightNumber)
    {
        return _assignmentsByFlight.TryGetValue(flightNumber, out var assignment)
            ? assignment.SlotTime
            : null;
    }

    public RunwaySlotAssignment? GetAssignment(string flightNumber)
    {
        return _assignmentsByFlight.TryGetValue(flightNumber, out var assignment)
            ? assignment
            : null;
    }

    public IEnumerable<RunwaySlotAssignment> GetAllAssignments()
    {
        return _assignmentsByTime.Values.OrderBy(assignment => assignment.SlotTime).ToArray();
    }

    private static void EnsureSlotAligned(TimeSpan slotTime)
    {
        if (slotTime < TimeSpan.Zero || slotTime.Ticks % SlotSize.Ticks != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(slotTime), "활주로 슬롯은 5분 단위여야 합니다.");
        }
    }

    private bool IsOccupiedByOther(TimeSpan slotTime, string firstFlightNumber, string secondFlightNumber, out string? occupyingFlightNumber)
    {
        if (_assignmentsByTime.TryGetValue(slotTime, out var occupyingAssignment) &&
            !string.Equals(occupyingAssignment.FlightNumber, firstFlightNumber, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(occupyingAssignment.FlightNumber, secondFlightNumber, StringComparison.OrdinalIgnoreCase))
        {
            occupyingFlightNumber = occupyingAssignment.FlightNumber;
            return true;
        }

        occupyingFlightNumber = null;
        return false;
    }

    private void EmitSlotAssignmentRejected(TimeSpan eventTime, string flightNumber, TimeSpan slotTime, string rejectionReason)
    {
        _eventSink.Emit(new SimEvent(
            eventTime,
            "SlotAssignmentRejected",
            new[]
            {
                SimEventField.FromString("level", "ERROR"),
                SimEventField.FromString("flight", flightNumber),
                SimEventField.FromString("runway", _runwayId),
                SimEventField.FromString("slot", slotTime.ToString(@"hh\:mm")),
                SimEventField.FromString("reason", rejectionReason),
            }));
    }
}
