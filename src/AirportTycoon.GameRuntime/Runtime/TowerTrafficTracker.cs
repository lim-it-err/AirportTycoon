using System.Numerics;
using AirportTycoon.Core.Logging;
using AirportTycoon.Core.Simulation;

namespace AirportTycoon.Game.Runtime;

public sealed class TowerTrafficTracker
{
    private readonly AirportLayout _layout;
    private readonly AirportScenario _scenario;
    private readonly Dictionary<string, FlightRotationPlan> _rotationByFlight;
    private readonly Dictionary<string, StandDefinition> _standsById;
    private readonly Dictionary<string, AircraftTypeDefinition> _aircraftTypesById;
    private readonly Dictionary<string, TowerTrack> _tracksByRotationId = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, BusTrack> _busTracksByTripId = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string?> _occupiedFlightByStandId = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _penaltyByStandId = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HoldState> _holdsByRotationId = new(StringComparer.OrdinalIgnoreCase);
    private readonly AirportRunwayLayout _activeRunway;
    private readonly string _arrivalHoldNodeId;
    private readonly string _departureHoldNodeId;
    private readonly string? _busGateNodeId;

    public TowerTrafficTracker(AirportLayout layout, AirportScenario scenario)
    {
        _layout = layout ?? throw new ArgumentNullException(nameof(layout));
        _scenario = scenario ?? throw new ArgumentNullException(nameof(scenario));
        _rotationByFlight = scenario.Rotations
            .SelectMany(rotation => new[]
            {
                new KeyValuePair<string, FlightRotationPlan>(rotation.ArrivalFlightNumber, rotation),
                new KeyValuePair<string, FlightRotationPlan>(rotation.DepartureFlightNumber, rotation),
            })
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
        _standsById = scenario.Stands.ToDictionary(stand => stand.StandId, StringComparer.OrdinalIgnoreCase);
        _aircraftTypesById = scenario.AircraftTypes.ToDictionary(type => type.TypeId, StringComparer.OrdinalIgnoreCase);
        _activeRunway = layout.Runways.First(runway => runway.Active);

        var holdNodes = layout.Nodes
            .Where(node => node.Kind == AirportLayoutNodeKind.HoldPoint)
            .OrderBy(node => node.NodeId, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (holdNodes.Length == 0)
        {
            throw new InvalidOperationException("관제탑 레이아웃에 holdPoint 노드가 없습니다.");
        }

        _arrivalHoldNodeId = holdNodes[0].NodeId;
        _departureHoldNodeId = holdNodes.Length > 1 ? holdNodes[1].NodeId : holdNodes[0].NodeId;
        _busGateNodeId = layout.Nodes.FirstOrDefault(node => node.Kind == AirportLayoutNodeKind.BusGate)?.NodeId;

        foreach (var stand in scenario.Stands)
        {
            _occupiedFlightByStandId[stand.StandId] = null;
            _penaltyByStandId[stand.StandId] = 0;
        }
    }

    public void ApplyEvents(IEnumerable<SimEventRecord> records)
    {
        foreach (var record in records ?? Array.Empty<SimEventRecord>())
        {
            ApplyEvent(record);
        }

        RecalculateHoldQueues();
    }

    public void Advance(double deltaSeconds, SimulationSpeed speed)
    {
        if (deltaSeconds <= 0)
        {
            return;
        }

        var speedMultiplier = speed switch
        {
            SimulationSpeed.OneX => 1.0f,
            SimulationSpeed.FourX => 4.0f,
            SimulationSpeed.SixteenX => 16.0f,
            _ => 1.0f,
        };

        foreach (var track in _tracksByRotationId.Values)
        {
            if (!track.IsAnimating || track.PathPoints.Count < 2)
            {
                continue;
            }

            track.PathProgress = Math.Min(1.0f, track.PathProgress + (float)(deltaSeconds * speedMultiplier * 0.18f));
            track.CurrentPosition = SamplePath(track.PathPoints, track.PathProgress);
            if (track.PathProgress >= 1.0f)
            {
                track.IsAnimating = false;
                track.CurrentPosition = track.PathPoints[^1];
                track.CurrentNodeId = ResolveClosestNodeId(track.CurrentPosition);
                if (track.PendingStateAfterAnimation == TowerTrackState.Parked)
                {
                    track.State = TowerTrackState.Parked;
                }
                else if (track.PendingStateAfterAnimation == TowerTrackState.Completed)
                {
                    track.State = TowerTrackState.Completed;
                }
            }
        }

        if (_scenario.BusFleet is null || _scenario.BusFleet.RoundTripMinutes <= 0)
        {
            return;
        }

        var progressDelta = (float)(deltaSeconds * speedMultiplier / _scenario.BusFleet.RoundTripMinutes);
        foreach (var busTrack in _busTracksByTripId.Values)
        {
            busTrack.Progress = Math.Min(0.995f, busTrack.Progress + progressDelta);
            busTrack.Position = SamplePath(busTrack.PathPoints, busTrack.Progress);
        }
    }

    public TowerViewState BuildViewState()
    {
        var aircraft = _tracksByRotationId.Values
            .Where(track => track.State != TowerTrackState.Completed)
            .Select(BuildAircraftVisual)
            .ToArray();
        var stands = _scenario.Stands
            .Select(stand => new TowerStandVisual(
                stand.StandId,
                stand.Type,
                _layout.GetStandNode(stand.StandId).Position,
                _occupiedFlightByStandId[stand.StandId],
                _penaltyByStandId[stand.StandId]))
            .ToArray();
        var congestions = BuildCongestions();
        var buses = _busTracksByTripId.Values
            .Select(track => new TowerBusVisual(
                track.TripId,
                track.FlightNumber,
                track.StandId,
                track.Phase,
                track.Position,
                track.Progress))
            .ToArray();
        return new TowerViewState(aircraft, stands, congestions, buses);
    }

    private void ApplyEvent(SimEventRecord record)
    {
        switch (record.Type)
        {
            case "AircraftLanded":
                HandleAircraftLanded(record);
                break;
            case "TaxiHold":
                HandleTaxiHold(record);
                break;
            case "BoardingHold":
                HandleBoardingHold(record);
                break;
            case "StandAssigned":
                HandleStandAssigned(record);
                break;
            case "StandReleased":
                HandleStandReleased(record);
                break;
            case "TurnAroundStarted":
                HandleTurnAroundStarted(record);
                break;
            case "ReadyForDeparture":
                HandleReadyForDeparture(record);
                break;
            case "AircraftDeparted":
                HandleAircraftDeparted(record);
                break;
            case "BusDispatched":
                HandleBusDispatched(record);
                break;
            case "BusReturned":
                HandleBusReturned(record);
                break;
        }
    }

    private void HandleAircraftLanded(SimEventRecord record)
    {
        var flight = GetField(record, "flight") ?? throw new InvalidOperationException("AircraftLanded 이벤트에 flight 가 없습니다.");
        var rotation = GetRotation(flight);
        var track = EnsureTrack(rotation);
        track.DisplayFlightNumber = rotation.ArrivalFlightNumber;
        track.State = TowerTrackState.TaxiIn;
        track.DelayMinutes = ParseInt(GetField(record, "delayMin"));
        StartAnimation(track, BuildRoute(_activeRunway.ThresholdNodeId, _activeRunway.ExitNodeId), TowerTrackState.TaxiIn, TowerTrackState.TaxiIn);
    }

    private void HandleTaxiHold(SimEventRecord record)
    {
        var flight = GetField(record, "flight") ?? throw new InvalidOperationException("TaxiHold 이벤트에 flight 가 없습니다.");
        var reason = GetField(record, "reason") ?? "UnknownHold";
        var rotation = GetRotation(flight);
        var track = EnsureTrack(rotation);
        track.DisplayFlightNumber = flight;

        if (string.Equals(reason, "BusQueue", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(track.StandId))
        {
            track.WaitingReason = reason;
            track.State = TowerTrackState.Parked;
            track.IsAnimating = false;
            return;
        }

        track.WaitingReason = reason;
        track.State = TowerTrackState.Holding;
        track.IsAnimating = false;

        _holdsByRotationId[rotation.RotationId] = new HoldState(
            string.Equals(flight, rotation.ArrivalFlightNumber, StringComparison.OrdinalIgnoreCase) ? TowerHoldZone.Arrival : TowerHoldZone.Departure,
            reason,
            track);
    }

    private void HandleBoardingHold(SimEventRecord record)
    {
        var flight = GetField(record, "flight") ?? throw new InvalidOperationException("BoardingHold 이벤트에 flight 가 없습니다.");
        var reason = GetField(record, "reason") ?? "UnknownHold";
        var rotation = GetRotation(flight);
        var track = EnsureTrack(rotation);
        track.DisplayFlightNumber = rotation.DepartureFlightNumber;
        track.WaitingReason = reason;
        track.State = TowerTrackState.Parked;
        track.IsAnimating = false;
    }

    private void HandleStandAssigned(SimEventRecord record)
    {
        var mode = GetField(record, "mode");
        if (string.Equals(mode, "Planned", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(mode, "ManualPreference", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var arrivalFlight = GetField(record, "arrivalFlight");
        var departureFlight = GetField(record, "departureFlight");
        var standId = GetField(record, "stand") ?? throw new InvalidOperationException("StandAssigned 이벤트에 stand 가 없습니다.");
        var penaltyMinutes = ParseInt(GetField(record, "penaltyMin"));
        var rotation = GetRotation(arrivalFlight ?? departureFlight ?? throw new InvalidOperationException("StandAssigned 이벤트에 flight 정보가 없습니다."));
        var track = EnsureTrack(rotation);
        var targetNode = _layout.GetStandNode(standId);

        foreach (var stand in _scenario.Stands.Select(item => item.StandId))
        {
            if (string.Equals(_occupiedFlightByStandId[stand], rotation.DepartureFlightNumber, StringComparison.OrdinalIgnoreCase))
            {
                _occupiedFlightByStandId[stand] = null;
                _penaltyByStandId[stand] = 0;
            }
        }

        _occupiedFlightByStandId[standId] = rotation.DepartureFlightNumber;
        _penaltyByStandId[standId] = penaltyMinutes;
        _holdsByRotationId.Remove(rotation.RotationId);

        track.StandId = standId;
        track.PenaltyMinutes = penaltyMinutes;
        track.WaitingReason = null;
        track.DisplayFlightNumber = rotation.ArrivalFlightNumber;

        var startNodeId = track.CurrentNodeId ??
            (track.State == TowerTrackState.Holding && track.HoldZone == TowerHoldZone.Arrival ? _arrivalHoldNodeId : _activeRunway.ExitNodeId);
        StartAnimation(track, BuildRoute(startNodeId, targetNode.NodeId), TowerTrackState.TaxiIn, TowerTrackState.Parked);
    }

    private void HandleStandReleased(SimEventRecord record)
    {
        var departureFlight = GetField(record, "departureFlight");
        if (string.IsNullOrWhiteSpace(departureFlight))
        {
            return;
        }

        var rotation = GetRotation(departureFlight);
        var standId = GetField(record, "stand");
        if (!string.IsNullOrWhiteSpace(standId) && _occupiedFlightByStandId.ContainsKey(standId))
        {
            _occupiedFlightByStandId[standId] = null;
            _penaltyByStandId[standId] = 0;
        }

        var track = EnsureTrack(rotation);
        if (string.Equals(track.StandId, standId, StringComparison.OrdinalIgnoreCase))
        {
            track.StandId = null;
        }
    }

    private void HandleTurnAroundStarted(SimEventRecord record)
    {
        var departureFlight = GetField(record, "departureFlight");
        if (string.IsNullOrWhiteSpace(departureFlight))
        {
            return;
        }

        var rotation = GetRotation(departureFlight);
        var track = EnsureTrack(rotation);
        track.DisplayFlightNumber = rotation.ArrivalFlightNumber;
        track.PenaltyMinutes = ParseInt(GetField(record, "penaltyMin"));
        track.State = TowerTrackState.Parked;
        track.WaitingReason = null;
    }

    private void HandleReadyForDeparture(SimEventRecord record)
    {
        var flight = GetField(record, "flight");
        if (string.IsNullOrWhiteSpace(flight))
        {
            return;
        }

        var rotation = GetRotation(flight);
        var track = EnsureTrack(rotation);
        track.DisplayFlightNumber = rotation.DepartureFlightNumber;
        track.State = TowerTrackState.Parked;
        track.PenaltyMinutes = ParseInt(GetField(record, "penaltyMin"));
        track.WaitingReason = null;
    }

    private void HandleAircraftDeparted(SimEventRecord record)
    {
        var flight = GetField(record, "flight");
        if (string.IsNullOrWhiteSpace(flight))
        {
            return;
        }

        var rotation = GetRotation(flight);
        var track = EnsureTrack(rotation);
        _holdsByRotationId.Remove(rotation.RotationId);
        track.DisplayFlightNumber = rotation.DepartureFlightNumber;
        track.WaitingReason = null;

        var startNodeId = track.StandId is not null
            ? _layout.GetStandNode(track.StandId).NodeId
            : track.CurrentNodeId ?? _activeRunway.ExitNodeId;
        StartAnimation(track, BuildRoute(startNodeId, _activeRunway.ThresholdNodeId), TowerTrackState.TaxiOut, TowerTrackState.Completed);
    }

    private void HandleBusDispatched(SimEventRecord record)
    {
        if (string.IsNullOrWhiteSpace(_busGateNodeId))
        {
            return;
        }

        var standId = GetField(record, "stand");
        var tripId = BuildBusTripId(record);
        if (string.IsNullOrWhiteSpace(standId) || string.IsNullOrWhiteSpace(tripId))
        {
            return;
        }

        var standNode = _layout.GetStandNode(standId);
        IReadOnlyList<Vector2> pathPoints;
        try
        {
            pathPoints = _layout.FindPathByKinds(_busGateNodeId, standNode.NodeId, AirportLayoutEdgeKind.BusRoad)
                .Concat(_layout.FindPathByKinds(standNode.NodeId, _busGateNodeId, AirportLayoutEdgeKind.BusRoad).Skip(1))
                .Select(nodeId => _layout.GetNode(nodeId).Position)
                .ToArray();
        }
        catch (InvalidOperationException)
        {
            return;
        }

        _busTracksByTripId[tripId] = new BusTrack(
            tripId,
            GetField(record, "flight") ?? standId,
            standId,
            GetField(record, "phase") ?? "unknown",
            pathPoints);
    }

    private void HandleBusReturned(SimEventRecord record)
    {
        var tripId = BuildBusTripId(record);
        if (string.IsNullOrWhiteSpace(tripId))
        {
            return;
        }

        _busTracksByTripId.Remove(tripId);
    }

    private FlightRotationPlan GetRotation(string flightNumber)
    {
        if (!_rotationByFlight.TryGetValue(flightNumber, out var rotation))
        {
            throw new InvalidOperationException($"관제탑 추적기에서 알 수 없는 항공편입니다: {flightNumber}");
        }

        return rotation;
    }

    private TowerTrack EnsureTrack(FlightRotationPlan rotation)
    {
        if (_tracksByRotationId.TryGetValue(rotation.RotationId, out var existing))
        {
            return existing;
        }

        var sizeClass = !string.IsNullOrWhiteSpace(rotation.AircraftTypeId) &&
                        _aircraftTypesById.TryGetValue(rotation.AircraftTypeId, out var aircraftType)
            ? aircraftType.SizeClass
            : AircraftSizeClass.Narrow;

        var track = new TowerTrack(
            rotation,
            sizeClass,
            _layout.GetNode(_activeRunway.ThresholdNodeId).Position,
            _activeRunway.ThresholdNodeId);
        _tracksByRotationId[rotation.RotationId] = track;
        return track;
    }

    private IReadOnlyList<Vector2> BuildRoute(string fromNodeId, string toNodeId)
    {
        return _layout.FindPath(fromNodeId, toNodeId)
            .Select(nodeId => _layout.GetNode(nodeId).Position)
            .ToArray();
    }

    private void StartAnimation(TowerTrack track, IReadOnlyList<Vector2> points, TowerTrackState movingState, TowerTrackState pendingStateAfterAnimation)
    {
        track.PathPoints = points;
        track.PathProgress = 0.0f;
        track.IsAnimating = points.Count > 1;
        track.State = movingState;
        track.PendingStateAfterAnimation = pendingStateAfterAnimation;
        track.CurrentPosition = points[0];
        track.CurrentNodeId = ResolveClosestNodeId(points[0]);
    }

    private string ResolveClosestNodeId(Vector2 position)
    {
        return _layout.Nodes
            .OrderBy(node => Vector2.Distance(node.Position, position))
            .First()
            .NodeId;
    }

    private TowerAircraftVisual BuildAircraftVisual(TowerTrack track)
    {
        if (_holdsByRotationId.TryGetValue(track.Plan.RotationId, out var hold))
        {
            track.HoldZone = hold.Zone;
            track.WaitingReason = hold.Reason;
            track.CurrentPosition = hold.Position;
        }

        var flight = track.DisplayFlightNumber;
        var isWaiting = track.State == TowerTrackState.Holding || !string.IsNullOrWhiteSpace(track.WaitingReason);
        var status = track.State switch
        {
            TowerTrackState.Holding => BoardFlightVisualStatus.Waiting,
            TowerTrackState.TaxiIn or TowerTrackState.TaxiOut => BoardFlightVisualStatus.Active,
            TowerTrackState.Completed => BoardFlightVisualStatus.Done,
            _ when isWaiting => BoardFlightVisualStatus.Waiting,
            _ => GetDelayStatus(track.DelayMinutes, track.PenaltyMinutes),
        };

        var opacity = track.State switch
        {
            TowerTrackState.TaxiIn when track.PathProgress < 0.2f => 0.45f + track.PathProgress * 2.75f,
            TowerTrackState.TaxiOut => Math.Max(0.0f, 1.0f - track.PathProgress * 0.85f),
            _ => 1.0f,
        };

        return new TowerAircraftVisual(
            track.Plan.RotationId,
            track.Plan.ArrivalFlightNumber,
            track.Plan.DepartureFlightNumber,
            flight,
            track.Plan.AircraftId,
            track.StandId,
            track.CurrentPosition,
            status,
            track.SizeClass,
            isWaiting,
            track.State == TowerTrackState.Parked,
            track.State == TowerTrackState.TaxiOut,
            track.WaitingReason,
            track.PenaltyMinutes,
            opacity);
    }

    private IReadOnlyList<TowerCongestionVisual> BuildCongestions()
    {
        var visuals = new List<TowerCongestionVisual>();
        foreach (var group in _holdsByRotationId.Values.GroupBy(hold => hold.Zone))
        {
            var severity = group.Count() switch
            {
                >= 5 => TowerCongestionSeverity.Red,
                >= 3 => TowerCongestionSeverity.Amber,
                _ => TowerCongestionSeverity.None,
            };

            if (severity == TowerCongestionSeverity.None)
            {
                continue;
            }

            var fromNodeId = group.Key == TowerHoldZone.Arrival ? _arrivalHoldNodeId : _departureHoldNodeId;
            var fromNode = _layout.GetNode(fromNodeId);
            var connectedTaxiNode = _layout.Edges
                .Where(edge => string.Equals(edge.FromNodeId, fromNodeId, StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(edge.ToNodeId, fromNodeId, StringComparison.OrdinalIgnoreCase))
                .Select(edge => string.Equals(edge.FromNodeId, fromNodeId, StringComparison.OrdinalIgnoreCase) ? edge.ToNodeId : edge.FromNodeId)
                .Select(_layout.GetNode)
                .FirstOrDefault(node => node.Kind == AirportLayoutNodeKind.Taxi) ?? fromNode;

            visuals.Add(new TowerCongestionVisual(
                $"{group.Key}:{fromNode.NodeId}->{connectedTaxiNode.NodeId}",
                fromNode.Position,
                connectedTaxiNode.Position,
                group.Count(),
                severity));
        }

        return visuals;
    }

    private void RecalculateHoldQueues()
    {
        foreach (var group in _holdsByRotationId.Values.GroupBy(hold => hold.Zone))
        {
            var anchor = _layout.GetNode(group.Key == TowerHoldZone.Arrival ? _arrivalHoldNodeId : _departureHoldNodeId).Position;
            var direction = group.Key == TowerHoldZone.Arrival
                ? new Vector2(-42.0f, 18.0f)
                : new Vector2(42.0f, -18.0f);

            var index = 0;
            foreach (var hold in group.OrderBy(item => item.Track.Plan.ArrivalSlotTime))
            {
                hold.Position = anchor + direction * index;
                hold.Track.CurrentPosition = hold.Position;
                hold.Track.CurrentNodeId = group.Key == TowerHoldZone.Arrival ? _arrivalHoldNodeId : _departureHoldNodeId;
                hold.Track.HoldZone = group.Key;
                index++;
            }
        }
    }

    private static Vector2 SamplePath(IReadOnlyList<Vector2> points, float progress)
    {
        if (points.Count == 1)
        {
            return points[0];
        }

        var segmentProgress = progress * (points.Count - 1);
        var segmentIndex = Math.Clamp((int)MathF.Floor(segmentProgress), 0, points.Count - 2);
        var localProgress = segmentProgress - segmentIndex;
        return Vector2.Lerp(points[segmentIndex], points[segmentIndex + 1], localProgress);
    }

    private static BoardFlightVisualStatus GetDelayStatus(int delayMinutes, int penaltyMinutes)
    {
        var total = delayMinutes + penaltyMinutes;
        if (total >= 15)
        {
            return BoardFlightVisualStatus.Danger;
        }

        if (total > 0)
        {
            return BoardFlightVisualStatus.Delay;
        }

        return BoardFlightVisualStatus.OnTime;
    }

    private static string? GetField(SimEventRecord record, string fieldName)
    {
        return record.Fields
            .FirstOrDefault(field => string.Equals(field.Name, fieldName, StringComparison.OrdinalIgnoreCase))
            ?.ToDisplayString();
    }

    private static int ParseInt(string? value)
    {
        return int.TryParse(value, out var parsed) ? parsed : 0;
    }

    private static string? BuildBusTripId(SimEventRecord record)
    {
        var rotationId = GetField(record, "rotationId");
        var phase = GetField(record, "phase");
        var tripIndex = GetField(record, "tripIndex");
        if (string.IsNullOrWhiteSpace(rotationId) || string.IsNullOrWhiteSpace(phase) || string.IsNullOrWhiteSpace(tripIndex))
        {
            return null;
        }

        return $"{rotationId}:{phase}:{tripIndex}";
    }

    private sealed class TowerTrack
    {
        public TowerTrack(FlightRotationPlan plan, AircraftSizeClass sizeClass, Vector2 currentPosition, string currentNodeId)
        {
            Plan = plan;
            SizeClass = sizeClass;
            CurrentPosition = currentPosition;
            CurrentNodeId = currentNodeId;
            DisplayFlightNumber = plan.ArrivalFlightNumber;
            PathPoints = new[] { currentPosition };
            State = TowerTrackState.TaxiIn;
            PendingStateAfterAnimation = TowerTrackState.TaxiIn;
            HoldZone = null;
        }

        public FlightRotationPlan Plan { get; }

        public AircraftSizeClass SizeClass { get; }

        public string DisplayFlightNumber { get; set; }

        public string? StandId { get; set; }

        public Vector2 CurrentPosition { get; set; }

        public string? CurrentNodeId { get; set; }

        public IReadOnlyList<Vector2> PathPoints { get; set; }

        public float PathProgress { get; set; }

        public bool IsAnimating { get; set; }

        public TowerTrackState State { get; set; }

        public TowerTrackState PendingStateAfterAnimation { get; set; }

        public int DelayMinutes { get; set; }

        public int PenaltyMinutes { get; set; }

        public string? WaitingReason { get; set; }

        public TowerHoldZone? HoldZone { get; set; }
    }

    private sealed class HoldState
    {
        public HoldState(TowerHoldZone zone, string reason, TowerTrack track)
        {
            Zone = zone;
            Reason = reason;
            Track = track;
            Position = track.CurrentPosition;
        }

        public TowerHoldZone Zone { get; }

        public string Reason { get; }

        public TowerTrack Track { get; }

        public Vector2 Position { get; set; }
    }

    private sealed class BusTrack
    {
        public BusTrack(string tripId, string flightNumber, string standId, string phase, IReadOnlyList<Vector2> pathPoints)
        {
            TripId = tripId;
            FlightNumber = flightNumber;
            StandId = standId;
            Phase = phase;
            PathPoints = pathPoints;
            Position = pathPoints[0];
        }

        public string TripId { get; }

        public string FlightNumber { get; }

        public string StandId { get; }

        public string Phase { get; }

        public IReadOnlyList<Vector2> PathPoints { get; }

        public float Progress { get; set; }

        public Vector2 Position { get; set; }
    }

    private enum TowerTrackState
    {
        TaxiIn,
        Holding,
        Parked,
        TaxiOut,
        Completed,
    }
}
