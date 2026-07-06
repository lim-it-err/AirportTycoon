using AirportTycoon.Core.Simulation;
using AirportTycoon.Game.Runtime;
using Godot;
using NumericsVector2 = System.Numerics.Vector2;

namespace AirportTycoon.Game.Scripts;

public partial class TowerViewControl : Control
{
    private readonly float[] _zoomLevels = { 0.82f, 1.28f };
    private readonly List<AircraftHit> _aircraftHits = new();
    private readonly List<StandHit> _standHits = new();
    private AirportLayout? _layout;
    private TowerViewState? _state;
    private BoardSnapshot? _boardSnapshot;
    private string? _selectedFlightNumber;
    private int _zoomIndex;
    private Vector2 _panOffset = Vector2.Zero;
    private bool _isPanning;
    private Vector2 _panAnchor;
    private Vector2 _panStartOffset;

    public event Action<string>? FlightSelected;

    public void SetTowerState(AirportLayout? layout, TowerViewState? state, BoardSnapshot? boardSnapshot, string? selectedFlightNumber)
    {
        _layout = layout;
        _state = state;
        _boardSnapshot = boardSnapshot;
        _selectedFlightNumber = selectedFlightNumber;
        QueueRedraw();
    }

    public void FocusFlight(string flightNumber)
    {
        if (_layout is null || _state is null)
        {
            return;
        }

        var aircraft = _state.Aircraft.FirstOrDefault(item =>
            string.Equals(item.DisplayFlightNumber, flightNumber, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(item.ArrivalFlightNumber, flightNumber, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(item.DepartureFlightNumber, flightNumber, StringComparison.OrdinalIgnoreCase));
        if (aircraft is null)
        {
            return;
        }

        var scale = GetScaleFactor();
        var worldCenter = ToGodot(_layout.ViewportSize) * 0.5f;
        _panOffset = Size * 0.5f - (ToGodot(aircraft.Position) - worldCenter) * scale;
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseButton mouseButton when mouseButton.ButtonIndex == MouseButton.Right && mouseButton.Pressed:
                _isPanning = true;
                _panAnchor = mouseButton.Position;
                _panStartOffset = _panOffset;
                break;
            case InputEventMouseButton mouseButton when mouseButton.ButtonIndex == MouseButton.Right && !mouseButton.Pressed:
                _isPanning = false;
                break;
            case InputEventMouseMotion motion when _isPanning:
                _panOffset = _panStartOffset + (motion.Position - _panAnchor);
                QueueRedraw();
                break;
            case InputEventMouseButton mouseButton when mouseButton.ButtonIndex == MouseButton.WheelUp && mouseButton.Pressed:
                _zoomIndex = Math.Min(_zoomLevels.Length - 1, _zoomIndex + 1);
                QueueRedraw();
                break;
            case InputEventMouseButton mouseButton when mouseButton.ButtonIndex == MouseButton.WheelDown && mouseButton.Pressed:
                _zoomIndex = Math.Max(0, _zoomIndex - 1);
                QueueRedraw();
                break;
            case InputEventMouseButton mouseButton when mouseButton.ButtonIndex == MouseButton.Left && mouseButton.Pressed:
                HandleSelection(mouseButton.Position);
                break;
        }
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("#0B1018"));
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("#24314A"), false, 1.0f);

        if (_layout is null || _state is null)
        {
            DrawCenteredText("관제탑 뷰 로딩 중...");
            return;
        }

        _aircraftHits.Clear();
        _standHits.Clear();

        DrawTaxiways();
        DrawCongestions();
        DrawRunways();
        DrawTerminalSilhouette();
        DrawStands();
        DrawBuses();
        DrawPassengerClusters();
        DrawAircraft();
        DrawViewHud();
    }

    private void HandleSelection(Vector2 position)
    {
        var aircraft = _aircraftHits.LastOrDefault(hit => hit.Rect.HasPoint(position));
        if (aircraft is not null)
        {
            FlightSelected?.Invoke(aircraft.FlightNumber);
            return;
        }

        var stand = _standHits.LastOrDefault(hit => hit.Rect.HasPoint(position));
        if (stand is not null && !string.IsNullOrWhiteSpace(stand.FlightNumber))
        {
            FlightSelected?.Invoke(stand.FlightNumber);
        }
    }

    private void DrawTaxiways()
    {
        if (_layout is null)
        {
            return;
        }

        foreach (var edge in _layout.Edges.Where(edge => edge.Kind == AirportLayoutEdgeKind.Taxiway))
        {
            var from = Transform(_layout.GetNode(edge.FromNodeId).Position);
            var to = Transform(_layout.GetNode(edge.ToNodeId).Position);
            DrawLine(from, to, new Color("#294157"), 10.0f);
        }

        foreach (var edge in _layout.Edges.Where(edge => edge.Kind == AirportLayoutEdgeKind.BusRoad))
        {
            var from = Transform(_layout.GetNode(edge.FromNodeId).Position);
            var to = Transform(_layout.GetNode(edge.ToNodeId).Position);
            DrawDashedLine(from, to, new Color(0.70f, 0.74f, 0.78f, 0.72f), 3.0f, 12.0f, 8.0f);
        }
    }

    private void DrawCongestions()
    {
        if (_state is null)
        {
            return;
        }

        foreach (var congestion in _state.Congestions)
        {
            var from = Transform(congestion.From);
            var to = Transform(congestion.To);
            var color = congestion.Severity == TowerCongestionSeverity.Red
                ? new Color("#C65858")
                : new Color("#D7A43A");
            DrawLine(from, to, color, congestion.Severity == TowerCongestionSeverity.Red ? 16.0f : 13.0f);
        }
    }

    private void DrawRunways()
    {
        if (_layout is null)
        {
            return;
        }

        foreach (var runway in _layout.Runways)
        {
            var threshold = Transform(_layout.GetNode(runway.ThresholdNodeId).Position);
            var exit = Transform(_layout.GetNode(runway.ExitNodeId).Position);
            var bodyColor = runway.Active ? new Color("#D6DEE9") : new Color(0.48f, 0.56f, 0.66f, 0.24f);
            DrawLine(threshold, exit, bodyColor, 28.0f);
            DrawLine(threshold, exit, new Color(0.09f, 0.12f, 0.17f, runway.Active ? 1.0f : 0.3f), 2.0f);

            var label = runway.Active ? runway.RunwayId : $"{runway.RunwayId} 비활성";
            DrawString(ThemeDB.FallbackFont, threshold + new Vector2(0.0f, -18.0f), label, HorizontalAlignment.Left, -1, 12, runway.Active ? new Color("#DCE6F5") : new Color("#6B7C94"));
        }
    }

    private void DrawTerminalSilhouette()
    {
        if (_state is null || _boardSnapshot is null)
        {
            return;
        }

        var contactStandVisuals = _state.Stands
            .Where(stand => stand.StandType != StandType.Remote)
            .OrderBy(stand => stand.Position.X)
            .ToArray();
        if (contactStandVisuals.Length == 0)
        {
            return;
        }

        var contactStandCenters = contactStandVisuals.Select(stand => Transform(stand.Position)).ToArray();
        var minX = contactStandCenters.Min(point => point.X) - 78.0f;
        var maxX = contactStandCenters.Max(point => point.X) + 78.0f;
        var topY = contactStandCenters.Min(point => point.Y) - 126.0f;
        var bottomY = contactStandCenters.Min(point => point.Y) - 18.0f;
        var terminalRect = new Rect2(minX, topY, maxX - minX, bottomY - topY);
        DrawRect(terminalRect, new Color("#1B2637"));
        DrawString(ThemeDB.FallbackFont, new Vector2(terminalRect.Position.X + 12.0f, terminalRect.Position.Y + 17.0f), "GMP TERMINAL", HorizontalAlignment.Left, terminalRect.Size.X - 24.0f, 12, new Color("#7D8EA8"));

        var zoneTop = terminalRect.Position.Y + 24.0f;
        var zoneHeight = terminalRect.Size.Y - 34.0f;
        var labelBandHeight = 22.0f;
        var dotAreaTopPadding = 29.0f;
        var zoneWidth = terminalRect.Size.X / contactStandVisuals.Length;
        for (var index = 0; index < contactStandVisuals.Length; index++)
        {
            var stand = contactStandVisuals[index];
            var boardStand = _boardSnapshot.Stands.FirstOrDefault(item => string.Equals(item.StandId, stand.StandId, StringComparison.OrdinalIgnoreCase));
            var waitingPassengerCount = boardStand?.WaitingPassengerCount ?? 0;
            var zoneRect = new Rect2(terminalRect.Position.X + zoneWidth * index, zoneTop, zoneWidth - 4.0f, zoneHeight);
            var labelBandRect = new Rect2(zoneRect.Position, new Vector2(zoneRect.Size.X, labelBandHeight));
            var dotAreaRect = new Rect2(zoneRect.Position.X + 6.0f, zoneRect.Position.Y + dotAreaTopPadding, Math.Max(0.0f, zoneRect.Size.X - 12.0f), Math.Max(0.0f, zoneRect.Size.Y - dotAreaTopPadding - 5.0f));
            DrawRect(zoneRect, GetHeatColor(waitingPassengerCount));
            DrawRect(labelBandRect, new Color(0.03f, 0.05f, 0.08f, 0.34f));
            DrawString(ThemeDB.FallbackFont, new Vector2(labelBandRect.Position.X + 6.0f, labelBandRect.Position.Y + 15.0f), $"{stand.StandId} {waitingPassengerCount}명", HorizontalAlignment.Left, labelBandRect.Size.X - 12.0f, 10, new Color("#DCE6F5"));

            if (boardStand is not null && waitingPassengerCount > 0)
            {
                DrawPassengerDots(dotAreaRect, waitingPassengerCount, boardStand.PassengerPhase, isRemote: false);
            }
        }
    }

    private void DrawStands()
    {
        if (_state is null)
        {
            return;
        }

        foreach (var stand in _state.Stands)
        {
            var boardStand = _boardSnapshot?.Stands.FirstOrDefault(item => string.Equals(item.StandId, stand.StandId, StringComparison.OrdinalIgnoreCase));
            var center = Transform(stand.Position);
            var rect = new Rect2(center.X - 36.0f, center.Y - 18.0f, 72.0f, 36.0f);
            var fill = string.IsNullOrWhiteSpace(stand.OccupiedFlightNumber)
                ? new Color("#101824")
                : new Color("#132739");
            DrawRect(rect, fill);

            var borderColor = stand.PenaltyMinutes > 0
                ? new Color("#D7A43A")
                : new Color("#46688F");
            DrawRect(rect, borderColor, false, stand.PenaltyMinutes > 0 ? 2.5f : 1.5f);

            var label = stand.StandType switch
            {
                StandType.ContactDouble => $"{stand.StandId} ⊫",
                StandType.Remote => $"{stand.StandId} 🚌",
                _ => stand.StandId,
            };
            DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 6.0f, rect.Position.Y + 13.0f), label, HorizontalAlignment.Left, rect.Size.X - 12.0f, 10, new Color("#9FB2CE"));

            if (!string.IsNullOrWhiteSpace(stand.OccupiedFlightNumber))
            {
                DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 6.0f, rect.Position.Y + 28.0f), AbbreviateTowerLabel(stand.OccupiedFlightNumber), HorizontalAlignment.Left, rect.Size.X - 12.0f, 9, new Color("#DCE6F5"));
            }

            if (boardStand?.HasBusQueue == true)
            {
                var busBadge = new Rect2(rect.Position.X - 4.0f, rect.End.Y + 4.0f, 82.0f, 16.0f);
                DrawRect(busBadge, new Color(0.18f, 0.13f, 0.04f, 0.90f));
                DrawRect(busBadge, new Color("#E5A93D"), false, 1.0f);
                DrawLine(new Vector2(rect.GetCenter().X, rect.End.Y), new Vector2(busBadge.Position.X + 10.0f, busBadge.Position.Y), new Color("#E5A93D"), 1.0f);
                DrawString(ThemeDB.FallbackFont, new Vector2(busBadge.Position.X + 4.0f, busBadge.Position.Y + 12.0f), "버스 대기", HorizontalAlignment.Left, busBadge.Size.X - 8.0f, 10, new Color("#F7D693"));
            }

            if (stand.PenaltyMinutes > 0)
            {
                DrawPenaltyBadge(new Rect2(rect.End.X - 34.0f, rect.Position.Y - 18.0f, 32.0f, 16.0f), $"+{stand.PenaltyMinutes}m");
            }

            _standHits.Add(new StandHit(rect, stand.OccupiedFlightNumber));
        }
    }

    private static string AbbreviateTowerLabel(string value)
    {
        return value.Length <= 6 ? value : value[..6];
    }

    private void DrawBuses()
    {
        if (_state is null)
        {
            return;
        }

        foreach (var bus in _state.Buses)
        {
            var center = Transform(bus.Position);
            var rect = new Rect2(center.X - 12.0f, center.Y - 7.0f, 24.0f, 14.0f);
            var color = string.Equals(bus.Phase, "boarding", StringComparison.OrdinalIgnoreCase)
                ? new Color("#E5A93D")
                : new Color("#9DB4C8");
            DrawRect(rect, new Color(0.06f, 0.08f, 0.11f, 0.86f));
            DrawRect(rect, color, false, 1.4f);
            DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 4.0f, rect.Position.Y + 11.0f), "🚌", HorizontalAlignment.Left, 16.0f, 10, color);
        }
    }

    private void DrawPassengerClusters()
    {
        if (_state is null || _boardSnapshot is null)
        {
            return;
        }

        foreach (var stand in _state.Stands.Where(stand => stand.StandType == StandType.Remote))
        {
            var boardStand = _boardSnapshot.Stands.FirstOrDefault(item => string.Equals(item.StandId, stand.StandId, StringComparison.OrdinalIgnoreCase));
            if (boardStand is null || boardStand.WaitingPassengerCount <= 0)
            {
                continue;
            }

            var anchor = Transform(stand.Position) + new Vector2(-54.0f, -32.0f);
            var dotAreaRect = new Rect2(anchor, new Vector2(64.0f, 36.0f));
            DrawPassengerDots(dotAreaRect, boardStand.WaitingPassengerCount, boardStand.PassengerPhase, isRemote: true);
        }
    }

    private void DrawAircraft()
    {
        if (_state is null)
        {
            return;
        }

        var waitingLabelRects = new List<Rect2>();
        var onboardWaits = BuildOnboardWaitVisuals().ToArray();
        var collapseOnboardWaits = ShouldCollapseOnboardWaits(onboardWaits);
        foreach (var aircraft in _state.Aircraft)
        {
            var flightSnapshot = GetFlightSnapshot(aircraft);
            var center = Transform(aircraft.Position);
            var size = aircraft.SizeClass == AircraftSizeClass.Wide ? new Vector2(16.0f, 12.0f) : new Vector2(12.0f, 9.0f);
            var bodyColor = GetStatusColor(aircraft.VisualStatus);
            bodyColor.A *= aircraft.Opacity;
            DrawAircraftGlyph(center, size, bodyColor, aircraft.Opacity);

            var selected = IsSelected(aircraft);
            if (selected)
            {
                DrawArc(center, size.X + 5.0f, 0.0f, Mathf.Tau, 32, new Color("#DCE6F5"), 2.0f);
            }

            if (aircraft.IsLocked)
            {
                DrawString(ThemeDB.FallbackFont, center + new Vector2(-6.0f, -16.0f), "🔒", HorizontalAlignment.Left, -1, 12, new Color("#DCE6F5"));
            }

            var waitText = ResolveWaitText(aircraft, flightSnapshot);
            var labelWidth = waitText is not null ? 148.0f : 108.0f;
            var labelRect = new Rect2(center.X - (labelWidth * 0.5f), center.Y + 14.0f, labelWidth, waitText is not null ? 34.0f : 18.0f);
            if (waitText is not null)
            {
                labelRect = ResolveWaitingLabelRect(labelRect, waitingLabelRects);
                waitingLabelRects.Add(labelRect);
            }
            else
            {
                labelRect = ClampLabelRect(labelRect);
            }

            DrawRect(labelRect, new Color(0.04f, 0.06f, 0.10f, 0.82f));
            DrawRect(labelRect, selected ? new Color("#DCE6F5") : new Color("#24314A"), false, selected ? 1.8f : 1.0f);
            DrawString(ThemeDB.FallbackFont, new Vector2(labelRect.Position.X + 6.0f, labelRect.Position.Y + 13.0f), aircraft.DisplayFlightNumber, HorizontalAlignment.Left, labelRect.Size.X - 12.0f, 11, GetStatusTextColor(aircraft.VisualStatus));

            if (waitText is not null)
            {
                DrawString(ThemeDB.FallbackFont, new Vector2(labelRect.Position.X + 6.0f, labelRect.Position.Y + 28.0f), $"⏸ {waitText}", HorizontalAlignment.Left, labelRect.Size.X - 12.0f, 10, new Color("#E5A93D"));
            }

            if (aircraft.PenaltyMinutes > 0 && waitText is null)
            {
                DrawPenaltyBadge(new Rect2(labelRect.End.X - 38.0f, labelRect.Position.Y - 10.0f, 36.0f, 16.0f), $"+{aircraft.PenaltyMinutes}m");
            }

            if (flightSnapshot is not null &&
                string.Equals(flightSnapshot.WaitingReason, "게이트 대기", StringComparison.OrdinalIgnoreCase) &&
                flightSnapshot.OnboardWaitMinutes > 0 &&
                !collapseOnboardWaits)
            {
                DrawOnboardWaitBadge(center, flightSnapshot.PassengerCount, flightSnapshot.OnboardWaitMinutes);
            }

            _aircraftHits.Add(new AircraftHit(labelRect.Grow(6.0f), aircraft.DisplayFlightNumber));
        }

        if (collapseOnboardWaits)
        {
            DrawOnboardWaitSummary(onboardWaits);
        }
    }

    private void DrawViewHud()
    {
        var zoomText = $"줌 {_zoomIndex + 1}/{_zoomLevels.Length}";
        DrawString(ThemeDB.FallbackFont, new Vector2(18.0f, Size.Y - 18.0f), "우클릭 팬 · 휠 줌 · Tab 뷰 전환", HorizontalAlignment.Left, -1, 12, new Color("#7D8EA8"));
        DrawString(ThemeDB.FallbackFont, new Vector2(Size.X - 110.0f, Size.Y - 18.0f), zoomText, HorizontalAlignment.Left, -1, 12, new Color("#7D8EA8"));
    }

    private void DrawPenaltyBadge(Rect2 rect, string text)
    {
        DrawRect(rect, new Color("#4A3616"));
        DrawRect(rect, new Color("#D7A43A"), false, 1.2f);
        DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 4.0f, rect.Position.Y + 12.0f), text, HorizontalAlignment.Left, rect.Size.X - 8.0f, 10, new Color("#F7D693"));
    }

    private void DrawOnboardWaitBadge(Vector2 center, int passengerCount, int onboardWaitMinutes)
    {
        var rect = new Rect2(center.X - 34.0f, center.Y - 46.0f, 68.0f, 24.0f);
        DrawRect(rect, new Color(0.31f, 0.09f, 0.09f, 0.92f));
        DrawRect(rect, new Color("#F09090"), false, 1.2f);
        DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 4.0f, rect.Position.Y + 11.0f), $"👥 {Math.Max(0, passengerCount)}명", HorizontalAlignment.Left, rect.Size.X - 8.0f, 10, new Color("#F9D1D1"));
        DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 4.0f, rect.Position.Y + 21.0f), $"{onboardWaitMinutes}분 대기", HorizontalAlignment.Left, rect.Size.X - 8.0f, 9, new Color("#F9D1D1"));
    }

    private void DrawOnboardWaitSummary(IReadOnlyList<OnboardWaitVisual> waits)
    {
        if (waits.Count == 0)
        {
            return;
        }

        var totalPassengers = waits.Sum(wait => wait.PassengerCount);
        var maxWaitMinutes = waits.Max(wait => wait.OnboardWaitMinutes);
        var minX = waits.Min(wait => wait.Center.X);
        var minY = waits.Min(wait => wait.Center.Y);
        var rect = new Rect2(minX - 24.0f, minY - 62.0f, 118.0f, 32.0f);
        DrawRect(rect, new Color(0.31f, 0.09f, 0.09f, 0.94f));
        DrawRect(rect, new Color("#F09090"), false, 1.4f);
        DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 7.0f, rect.Position.Y + 13.0f), $"✈{waits.Count} · {totalPassengers}명 대기", HorizontalAlignment.Left, rect.Size.X - 14.0f, 11, new Color("#F9D1D1"));
        DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + 7.0f, rect.Position.Y + 27.0f), $"최대 {maxWaitMinutes}분 · 라벨 접힘", HorizontalAlignment.Left, rect.Size.X - 14.0f, 9, new Color("#F9D1D1"));

        foreach (var wait in waits)
        {
            DrawLine(rect.End with { Y = rect.Position.Y + rect.Size.Y * 0.5f }, wait.Center + new Vector2(0.0f, -12.0f), new Color(0.94f, 0.56f, 0.56f, 0.58f), 1.0f);
        }
    }

    private OnboardWaitVisual[] BuildOnboardWaitVisuals()
    {
        if (_state is null)
        {
            return Array.Empty<OnboardWaitVisual>();
        }

        return _state.Aircraft
            .Select(aircraft => new { Aircraft = aircraft, Snapshot = GetFlightSnapshot(aircraft) })
            .Where(item => item.Snapshot is not null &&
                           string.Equals(item.Snapshot.WaitingReason, "게이트 대기", StringComparison.OrdinalIgnoreCase) &&
                           item.Snapshot.OnboardWaitMinutes > 0)
            .Select(item => new OnboardWaitVisual(
                Transform(item.Aircraft.Position),
                Math.Max(0, item.Snapshot!.PassengerCount),
                item.Snapshot.OnboardWaitMinutes))
            .ToArray();
    }

    private static bool ShouldCollapseOnboardWaits(IReadOnlyList<OnboardWaitVisual> waits)
    {
        if (waits.Count < 2)
        {
            return false;
        }

        for (var left = 0; left < waits.Count; left++)
        {
            for (var right = left + 1; right < waits.Count; right++)
            {
                if (waits[left].Center.DistanceTo(waits[right].Center) < 112.0f)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void DrawPassengerDots(Rect2 area, int passengerCount, PassengerPhase? phase, bool isRemote)
    {
        var dotCount = Math.Clamp((int)Math.Ceiling(passengerCount / 10.0d), 1, 24);
        var columns = Math.Max(1, Math.Min(6, (int)Math.Floor(area.Size.X / 8.0f)));
        var pulse = (float)((Time.GetTicksMsec() % 1200L) / 1200.0d);
        for (var index = 0; index < dotCount; index++)
        {
            var column = index % columns;
            var row = index / columns;
            var drift = phase == PassengerPhase.Boarding
                ? pulse * (isRemote ? 26.0f : 14.0f)
                : 0.0f;
            var point = area.Position + new Vector2(column * 8.0f + drift + 2.0f, row * 8.0f + (column % 2 == 0 ? 0.0f : 2.0f) + 2.0f);
            if (point.X > area.End.X - 2.0f || point.Y > area.End.Y - 2.0f)
            {
                continue;
            }

            DrawCircle(point, 2.5f, isRemote ? new Color("#E5A93D") : new Color("#6BC7D7"));
        }
    }

    private static Color GetHeatColor(int waitingPassengerCount)
    {
        return waitingPassengerCount switch
        {
            >= 140 => new Color(0.82f, 0.28f, 0.28f, 0.34f),
            >= 70 => new Color(0.90f, 0.66f, 0.24f, 0.26f),
            > 0 => new Color(0.22f, 0.63f, 0.82f, 0.18f),
            _ => new Color(0.0f, 0.0f, 0.0f, 0.0f),
        };
    }

    private void DrawDashedLine(Vector2 from, Vector2 to, Color color, float width, float dashLength, float gapLength)
    {
        var direction = to - from;
        var length = direction.Length();
        if (length <= 0.01f)
        {
            return;
        }

        var normal = direction / length;
        var drawn = 0.0f;
        while (drawn < length)
        {
            var dashStart = from + normal * drawn;
            var dashEnd = from + normal * Math.Min(length, drawn + dashLength);
            DrawLine(dashStart, dashEnd, color, width);
            drawn += dashLength + gapLength;
        }
    }

    private void DrawAircraftGlyph(Vector2 center, Vector2 size, Color bodyColor, float opacity)
    {
        var outline = new Color(0.03f, 0.05f, 0.08f, opacity);
        var fuselage = new[]
        {
            center + new Vector2(0.0f, -size.Y * 1.2f),
            center + new Vector2(size.X * 0.24f, -size.Y * 0.35f),
            center + new Vector2(size.X * 0.22f, size.Y * 1.1f),
            center + new Vector2(0.0f, size.Y * 1.35f),
            center + new Vector2(-size.X * 0.22f, size.Y * 1.1f),
            center + new Vector2(-size.X * 0.24f, -size.Y * 0.35f),
        };
        var wings = new[]
        {
            center + new Vector2(-size.X * 1.3f, -size.Y * 0.05f),
            center + new Vector2(-size.X * 0.18f, size.Y * 0.2f),
            center + new Vector2(size.X * 0.18f, size.Y * 0.2f),
            center + new Vector2(size.X * 1.3f, -size.Y * 0.05f),
            center + new Vector2(size.X * 1.05f, -size.Y * 0.42f),
            center + new Vector2(-size.X * 1.05f, -size.Y * 0.42f),
        };
        var tail = new[]
        {
            center + new Vector2(-size.X * 0.62f, size.Y * 0.88f),
            center + new Vector2(-size.X * 0.12f, size.Y * 0.58f),
            center + new Vector2(size.X * 0.12f, size.Y * 0.58f),
            center + new Vector2(size.X * 0.62f, size.Y * 0.88f),
            center + new Vector2(size.X * 0.52f, size.Y * 1.18f),
            center + new Vector2(-size.X * 0.52f, size.Y * 1.18f),
        };

        DrawColoredPolygon(wings, bodyColor);
        DrawPolyline(wings.Append(wings[0]).ToArray(), outline, 1.1f);
        DrawColoredPolygon(tail, bodyColor);
        DrawPolyline(tail.Append(tail[0]).ToArray(), outline, 1.0f);
        DrawColoredPolygon(fuselage, bodyColor);
        DrawPolyline(fuselage.Append(fuselage[0]).ToArray(), outline, 1.3f);
    }

    private BoardFlightSnapshot? GetFlightSnapshot(TowerAircraftVisual aircraft)
    {
        return _boardSnapshot?.Flights.FirstOrDefault(item =>
            string.Equals(item.FlightNumber, aircraft.DisplayFlightNumber, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(item.FlightNumber, aircraft.ArrivalFlightNumber, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(item.FlightNumber, aircraft.DepartureFlightNumber, StringComparison.OrdinalIgnoreCase));
    }

    private static string? ResolveWaitText(TowerAircraftVisual aircraft, BoardFlightSnapshot? flightSnapshot)
    {
        var reason = !string.IsNullOrWhiteSpace(flightSnapshot?.WaitingReason)
            ? flightSnapshot.WaitingReason
            : aircraft.WaitingReason;
        if (string.IsNullOrWhiteSpace(reason))
        {
            return null;
        }

        var text = FormatWaitingReason(reason);
        return flightSnapshot is not null && string.Equals(text, "게이트 대기", StringComparison.OrdinalIgnoreCase)
            ? $"{text} {FormatElapsed(flightSnapshot.OnboardWaitMinutes)}"
            : text;
    }

    private static string FormatWaitingReason(string waitingReason)
    {
        return waitingReason switch
        {
            _ when string.Equals(waitingReason, "NoGateAvailable", StringComparison.OrdinalIgnoreCase) => "게이트 대기",
            _ when string.Equals(waitingReason, "StandOverlapMaterialized", StringComparison.OrdinalIgnoreCase) => "게이트 대기",
            _ when string.Equals(waitingReason, "BusQueue", StringComparison.OrdinalIgnoreCase) => "버스 대기",
            _ => waitingReason,
        };
    }

    private static string FormatElapsed(int minutes)
    {
        var safeMinutes = Math.Max(0, minutes);
        return $"{safeMinutes / 60}:{safeMinutes % 60:00}";
    }

    private Rect2 ResolveWaitingLabelRect(Rect2 baseRect, IReadOnlyList<Rect2> existingRects)
    {
        var candidate = ClampLabelRect(baseRect);
        for (var attempt = 0; attempt < 6; attempt++)
        {
            if (existingRects.All(rect => !rect.Intersects(candidate)))
            {
                return candidate;
            }

            var horizontalOffset = attempt % 2 == 0 ? 42.0f : -42.0f;
            candidate = ClampLabelRect(new Rect2(baseRect.Position + new Vector2(horizontalOffset, 16.0f * (attempt + 1)), baseRect.Size));
        }

        return candidate;
    }

    private Rect2 ClampLabelRect(Rect2 rect)
    {
        var x = Math.Clamp(rect.Position.X, 4.0f, Math.Max(4.0f, Size.X - rect.Size.X - 4.0f));
        var y = Math.Clamp(rect.Position.Y, 4.0f, Math.Max(4.0f, Size.Y - rect.Size.Y - 4.0f));
        return new Rect2(x, y, rect.Size);
    }

    private void DrawCenteredText(string text)
    {
        var font = ThemeDB.FallbackFont;
        var fontSize = 14;
        var textSize = font.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize);
        var position = (Size - textSize) * 0.5f + new Vector2(0.0f, textSize.Y);
        DrawString(font, position, text, HorizontalAlignment.Left, -1, fontSize, new Color("#C9D4E5"));
    }

    private Vector2 Transform(NumericsVector2 worldPosition)
    {
        if (_layout is null)
        {
            return Vector2.Zero;
        }

        var world = ToGodot(worldPosition);
        var worldCenter = ToGodot(_layout.ViewportSize) * 0.5f;
        var scaled = (world - worldCenter) * GetScaleFactor();
        return scaled + Size * 0.5f + _panOffset;
    }

    private float GetScaleFactor()
    {
        if (_layout is null || _layout.ViewportSize.X <= 0 || _layout.ViewportSize.Y <= 0)
        {
            return 1.0f;
        }

        var fitScale = Math.Min(Size.X / _layout.ViewportSize.X, Size.Y / _layout.ViewportSize.Y);
        return fitScale * _zoomLevels[_zoomIndex];
    }

    private bool IsSelected(TowerAircraftVisual aircraft)
    {
        return string.Equals(_selectedFlightNumber, aircraft.DisplayFlightNumber, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(_selectedFlightNumber, aircraft.ArrivalFlightNumber, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(_selectedFlightNumber, aircraft.DepartureFlightNumber, StringComparison.OrdinalIgnoreCase);
    }

    private static Color GetStatusColor(BoardFlightVisualStatus status)
    {
        return status switch
        {
            BoardFlightVisualStatus.OnTime => new Color("#2A3A54"),
            BoardFlightVisualStatus.Active => new Color("#10424B"),
            BoardFlightVisualStatus.Delay => new Color("#4A3616"),
            BoardFlightVisualStatus.Danger => new Color("#4A1F1F"),
            BoardFlightVisualStatus.Waiting => new Color("#3A2E14"),
            BoardFlightVisualStatus.Done => new Color("#1A2233"),
            _ => new Color("#2A3A54"),
        };
    }

    private static Color GetStatusTextColor(BoardFlightVisualStatus status)
    {
        return status switch
        {
            BoardFlightVisualStatus.OnTime => new Color("#9FB2CE"),
            BoardFlightVisualStatus.Active => new Color("#35C4D7"),
            BoardFlightVisualStatus.Delay => new Color("#E5A93D"),
            BoardFlightVisualStatus.Danger => new Color("#F09090"),
            BoardFlightVisualStatus.Waiting => new Color("#E5A93D"),
            BoardFlightVisualStatus.Done => new Color("#6A7890"),
            _ => new Color("#C9D4E5"),
        };
    }

    private static Vector2 ToGodot(NumericsVector2 value)
    {
        return new Vector2(value.X, value.Y);
    }

    private sealed record AircraftHit(Rect2 Rect, string FlightNumber);

    private sealed record StandHit(Rect2 Rect, string? FlightNumber);

    private sealed record OnboardWaitVisual(Vector2 Center, int PassengerCount, int OnboardWaitMinutes);
}
